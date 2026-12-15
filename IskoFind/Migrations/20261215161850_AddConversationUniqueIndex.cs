using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IskoFind.Migrations
{
    /// <inheritdoc />
    public partial class AddConversationUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Conversations_ItemId",
                table: "Conversations");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_ItemId_InitiatorId",
                table: "Conversations",
                columns: new[] { "ItemId", "InitiatorId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Conversations_ItemId_InitiatorId",
                table: "Conversations");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_ItemId",
                table: "Conversations",
                column: "ItemId");
        }
    }
}
