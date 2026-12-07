using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IncidentInvestigator.Infrastructure.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class SingularPascalCaseTableNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_evidence_investigations",
                schema: "investigator",
                table: "evidence");

            migrationBuilder.DropForeignKey(
                name: "FK_hypotheses_investigations",
                schema: "investigator",
                table: "hypotheses");

            migrationBuilder.DropForeignKey(
                name: "FK_reports_investigations",
                schema: "investigator",
                table: "reports");

            migrationBuilder.DropForeignKey(
                name: "FK_tool_calls_investigations",
                schema: "investigator",
                table: "tool_calls");

            migrationBuilder.DropPrimaryKey(
                name: "PK_evidence",
                schema: "investigator",
                table: "evidence");

            migrationBuilder.DropPrimaryKey(
                name: "PK_tool_calls",
                schema: "investigator",
                table: "tool_calls");

            migrationBuilder.DropPrimaryKey(
                name: "PK_reports",
                schema: "investigator",
                table: "reports");

            migrationBuilder.DropPrimaryKey(
                name: "PK_investigations",
                schema: "investigator",
                table: "investigations");

            migrationBuilder.DropPrimaryKey(
                name: "PK_hypotheses",
                schema: "investigator",
                table: "hypotheses");

            migrationBuilder.RenameTable(
                name: "evidence",
                schema: "investigator",
                newName: "Evidence",
                newSchema: "investigator");

            migrationBuilder.RenameTable(
                name: "tool_calls",
                schema: "investigator",
                newName: "ToolCall",
                newSchema: "investigator");

            migrationBuilder.RenameTable(
                name: "reports",
                schema: "investigator",
                newName: "Report",
                newSchema: "investigator");

            migrationBuilder.RenameTable(
                name: "investigations",
                schema: "investigator",
                newName: "Investigation",
                newSchema: "investigator");

            migrationBuilder.RenameTable(
                name: "hypotheses",
                schema: "investigator",
                newName: "Hypothesis",
                newSchema: "investigator");

            migrationBuilder.RenameIndex(
                name: "IX_evidence_InvestigationId_DedupKey",
                schema: "investigator",
                table: "Evidence",
                newName: "IX_Evidence_InvestigationId_DedupKey");

            migrationBuilder.RenameIndex(
                name: "IX_tool_calls_InvestigationId",
                schema: "investigator",
                table: "ToolCall",
                newName: "IX_ToolCall_InvestigationId");

            migrationBuilder.RenameIndex(
                name: "IX_investigations_IdempotencyKey",
                schema: "investigator",
                table: "Investigation",
                newName: "IX_Investigation_IdempotencyKey");

            migrationBuilder.RenameIndex(
                name: "IX_investigations_CompletedAt",
                schema: "investigator",
                table: "Investigation",
                newName: "IX_Investigation_CompletedAt");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Evidence",
                schema: "investigator",
                table: "Evidence",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ToolCall",
                schema: "investigator",
                table: "ToolCall",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Report",
                schema: "investigator",
                table: "Report",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Investigation",
                schema: "investigator",
                table: "Investigation",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Hypothesis",
                schema: "investigator",
                table: "Hypothesis",
                columns: new[] { "InvestigationId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Evidence_Investigation_InvestigationId",
                schema: "investigator",
                table: "Evidence",
                column: "InvestigationId",
                principalSchema: "investigator",
                principalTable: "Investigation",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Hypothesis_Investigation_InvestigationId",
                schema: "investigator",
                table: "Hypothesis",
                column: "InvestigationId",
                principalSchema: "investigator",
                principalTable: "Investigation",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Report_Investigation_Id",
                schema: "investigator",
                table: "Report",
                column: "Id",
                principalSchema: "investigator",
                principalTable: "Investigation",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ToolCall_Investigation_InvestigationId",
                schema: "investigator",
                table: "ToolCall",
                column: "InvestigationId",
                principalSchema: "investigator",
                principalTable: "Investigation",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Evidence_Investigation_InvestigationId",
                schema: "investigator",
                table: "Evidence");

            migrationBuilder.DropForeignKey(
                name: "FK_Hypothesis_Investigation_InvestigationId",
                schema: "investigator",
                table: "Hypothesis");

            migrationBuilder.DropForeignKey(
                name: "FK_Report_Investigation_Id",
                schema: "investigator",
                table: "Report");

            migrationBuilder.DropForeignKey(
                name: "FK_ToolCall_Investigation_InvestigationId",
                schema: "investigator",
                table: "ToolCall");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Evidence",
                schema: "investigator",
                table: "Evidence");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ToolCall",
                schema: "investigator",
                table: "ToolCall");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Report",
                schema: "investigator",
                table: "Report");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Investigation",
                schema: "investigator",
                table: "Investigation");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Hypothesis",
                schema: "investigator",
                table: "Hypothesis");

            migrationBuilder.RenameTable(
                name: "Evidence",
                schema: "investigator",
                newName: "evidence",
                newSchema: "investigator");

            migrationBuilder.RenameTable(
                name: "ToolCall",
                schema: "investigator",
                newName: "tool_calls",
                newSchema: "investigator");

            migrationBuilder.RenameTable(
                name: "Report",
                schema: "investigator",
                newName: "reports",
                newSchema: "investigator");

            migrationBuilder.RenameTable(
                name: "Investigation",
                schema: "investigator",
                newName: "investigations",
                newSchema: "investigator");

            migrationBuilder.RenameTable(
                name: "Hypothesis",
                schema: "investigator",
                newName: "hypotheses",
                newSchema: "investigator");

            migrationBuilder.RenameIndex(
                name: "IX_Evidence_InvestigationId_DedupKey",
                schema: "investigator",
                table: "evidence",
                newName: "IX_evidence_InvestigationId_DedupKey");

            migrationBuilder.RenameIndex(
                name: "IX_ToolCall_InvestigationId",
                schema: "investigator",
                table: "tool_calls",
                newName: "IX_tool_calls_InvestigationId");

            migrationBuilder.RenameIndex(
                name: "IX_Investigation_IdempotencyKey",
                schema: "investigator",
                table: "investigations",
                newName: "IX_investigations_IdempotencyKey");

            migrationBuilder.RenameIndex(
                name: "IX_Investigation_CompletedAt",
                schema: "investigator",
                table: "investigations",
                newName: "IX_investigations_CompletedAt");

            migrationBuilder.AddPrimaryKey(
                name: "PK_evidence",
                schema: "investigator",
                table: "evidence",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_tool_calls",
                schema: "investigator",
                table: "tool_calls",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_reports",
                schema: "investigator",
                table: "reports",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_investigations",
                schema: "investigator",
                table: "investigations",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_hypotheses",
                schema: "investigator",
                table: "hypotheses",
                columns: new[] { "InvestigationId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_evidence_investigations",
                schema: "investigator",
                table: "evidence",
                column: "InvestigationId",
                principalSchema: "investigator",
                principalTable: "investigations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_hypotheses_investigations",
                schema: "investigator",
                table: "hypotheses",
                column: "InvestigationId",
                principalSchema: "investigator",
                principalTable: "investigations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_reports_investigations",
                schema: "investigator",
                table: "reports",
                column: "Id",
                principalSchema: "investigator",
                principalTable: "investigations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_tool_calls_investigations",
                schema: "investigator",
                table: "tool_calls",
                column: "InvestigationId",
                principalSchema: "investigator",
                principalTable: "investigations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
