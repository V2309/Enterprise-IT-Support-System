using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Services.Knowledge;
using DeskPilot.Shared.DTO;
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
        public async Task<ActionResult<KnowledgeArticleDto>> GetById(Guid id, CancellationToken ct = default)
        {
            var article = await _knowledgeService.GetByIdAsync(id, ct);
            if (article == null) return NotFound(new { message = "Tài liệu không tồn tại." });
            return Ok(article);
        }

        // GET api/knowledge/search?q=may+in+tang+3&topK=3
        [HttpGet("search")]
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
        public async Task<ActionResult<KnowledgeAskResponseDto>> Ask(
            [FromBody] KnowledgeAskRequest request,
            CancellationToken ct = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Query))
            {
                return BadRequest(new { message = "Câu hỏi không được để trống." });
            }

            var response = await _knowledgeService.AskAsync(request.Query, request.TopK, ct);
            return Ok(response);
        }

        // POST api/knowledge
        [HttpPost]
        public async Task<ActionResult<KnowledgeArticleDto>> Create(
            [FromBody] KnowledgeArticleUpsertRequest request,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Content))
            {
                return BadRequest(new { message = "Tiêu đề và nội dung tài liệu là bắt buộc." });
            }

            var created = await _knowledgeService.CreateAsync(request, ct);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }

        // PUT api/knowledge/{id:guid}
        [HttpPut("{id:guid}")]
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
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct = default)
        {
            var deleted = await _knowledgeService.DeleteAsync(id, ct);
            if (!deleted) return NotFound(new { message = "Tài liệu không tồn tại." });
            return NoContent();
        }
    }
}
