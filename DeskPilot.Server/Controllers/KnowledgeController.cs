using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Security;
using DeskPilot.Server.Services.Knowledge;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class KnowledgeController : ControllerBase
    {
        private readonly IKnowledgeBaseService _knowledgeService;

        public KnowledgeController(IKnowledgeBaseService knowledgeService)
        {
            _knowledgeService = knowledgeService;
        }

        // GET api/knowledge?category=Network&isActive=true&search=VPN
        [HttpGet]
        [RequirePermission(Permissions.KnowledgeManage, Permissions.DashboardView)]
        public async Task<ActionResult<List<KnowledgeArticleDto>>> GetAll(
            [FromQuery] string? category,
            [FromQuery] bool? isActive,
            [FromQuery] string? search,
            CancellationToken ct = default)
        {
            var articles = await _knowledgeService.GetAllAsync(category, isActive, search, ct);
            return Ok(articles);
        }

        // GET api/knowledge/{id:guid}
        [HttpGet("{id:guid}")]
        [RequirePermission(Permissions.KnowledgeManage, Permissions.DashboardView)]
        public async Task<ActionResult<KnowledgeArticleDto>> GetById(Guid id, CancellationToken ct = default)
        {
            var article = await _knowledgeService.GetByIdAsync(id, ct);
            if (article == null) return NotFound(new { message = "Tài liệu không tồn tại." });
            return Ok(article);
        }

        // GET api/knowledge/search?q=may+in+tang+3&topK=3
        [HttpGet("search")]
        [RequirePermission(Permissions.KnowledgeManage, Permissions.DashboardView)]
        public async Task<ActionResult<List<KnowledgeSearchHitDto>>> Search(
            [FromQuery] string q,
            [FromQuery] int topK = 3,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(q)) return Ok(new List<KnowledgeSearchHitDto>());
            var hits = await _knowledgeService.SearchAsync(q, topK, minScore: 0.15, ct);
            return Ok(hits);
        }

        // POST api/knowledge/ask (Full Hybrid RAG Q&A with formatted answer + citations)
        [HttpPost("ask")]
        [RequirePermission(Permissions.KnowledgeManage, Permissions.AiCopilot)]
        public async Task<ActionResult<KnowledgeAskResponseDto>> Ask(
            [FromBody] KnowledgeAskRequest request,
            CancellationToken ct = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Query))
            {
                return BadRequest(new { message = "Câu hỏi không được để trống." });
            }

            var response = await _knowledgeService.AskAsync(request.Query, request.TopK, request.History, ct);
            return Ok(response);
        }

        // POST api/knowledge/ask/stream (Server-Sent Events streaming RAG Q&A — 0 extra tokens, live ChatGPT-like deltas)
        [HttpPost("ask/stream")]
        [RequirePermission(Permissions.KnowledgeManage, Permissions.AiCopilot)]
        public async Task AskStream(
            [FromBody] KnowledgeAskRequest request,
            CancellationToken ct = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Query))
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                await Response.WriteAsJsonAsync(new { message = "Câu hỏi không được để trống." }, ct);
                return;
            }

            Response.StatusCode = StatusCodes.Status200OK;
            Response.ContentType = "text/event-stream; charset=utf-8";
            Response.Headers.CacheControl = "no-cache";
            Response.Headers["X-Accel-Buffering"] = "no";

            var jsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            using var writeGate = new SemaphoreSlim(1, 1);

            async Task WriteEventAsync(KnowledgeAskStreamEventDto evt)
            {
                var line = $"data: {JsonSerializer.Serialize(evt, jsonOpts)}\n\n";
                var bytes = Encoding.UTF8.GetBytes(line);
                await writeGate.WaitAsync(ct);
                try
                {
                    await Response.Body.WriteAsync(bytes, ct);
                    await Response.Body.FlushAsync(ct);
                }
                finally
                {
                    writeGate.Release();
                }
            }

            try
            {
                var finalResponse = await _knowledgeService.AskStreamAsync(
                    request.Query,
                    request.TopK,
                    request.History,
                    delta => WriteEventAsync(new KnowledgeAskStreamEventDto { Type = "delta", Delta = delta }),
                    ct);

                await WriteEventAsync(new KnowledgeAskStreamEventDto
                {
                    Type = "done",
                    Response = finalResponse
                });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Client đóng kết nối sớm
            }
            catch (Exception ex)
            {
                await WriteEventAsync(new KnowledgeAskStreamEventDto
                {
                    Type = "error",
                    Error = ex.Message
                });
            }
        }

        // POST api/knowledge
        [HttpPost]
        [RequirePermission(Permissions.KnowledgeManage)]
        public async Task<ActionResult<KnowledgeArticleDto>> Create(
            [FromBody] KnowledgeArticleUpsertRequest request,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Content))
            {
                return BadRequest(new { message = "Tiêu đề và nội dung tài liệu là bắt buộc." });
            }

            if (string.IsNullOrWhiteSpace(request.Author))
            {
                request.Author = HttpContext.GetAuthContext().OperatorName;
            }

            var created = await _knowledgeService.CreateAsync(request, ct);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }

        // PUT api/knowledge/{id:guid}
        [HttpPut("{id:guid}")]
        [RequirePermission(Permissions.KnowledgeManage)]
        public async Task<ActionResult<KnowledgeArticleDto>> Update(
            Guid id,
            [FromBody] KnowledgeArticleUpsertRequest request,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Content))
            {
                return BadRequest(new { message = "Tiêu đề và nội dung tài liệu là bắt buộc." });
            }

            var updated = await _knowledgeService.UpdateAsync(id, request, ct);
            if (updated == null) return NotFound(new { message = "Tài liệu không tồn tại." });
            return Ok(updated);
        }

        // DELETE api/knowledge/{id:guid}
        [HttpDelete("{id:guid}")]
        [RequirePermission(Permissions.KnowledgeManage)]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct = default)
        {
            var deleted = await _knowledgeService.DeleteAsync(id, ct);
            if (!deleted) return NotFound(new { message = "Tài liệu không tồn tại." });
            return NoContent();
        }
    }
}
