using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DeskPilot.Server.Migrations
{
    /// <inheritdoc />
    public partial class StandardizeRagEmbeddingsAndContentHash : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "content_hash",
                table: "knowledge_chunks",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "embedding_model",
                table: "knowledge_chunks",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_chunks_embedding_model",
                table: "knowledge_chunks",
                column: "embedding_model");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_knowledge_chunks_embedding_model",
                table: "knowledge_chunks");

            migrationBuilder.DropColumn(
                name: "content_hash",
                table: "knowledge_chunks");

            migrationBuilder.DropColumn(
                name: "embedding_model",
                table: "knowledge_chunks");
        }
    }
}
