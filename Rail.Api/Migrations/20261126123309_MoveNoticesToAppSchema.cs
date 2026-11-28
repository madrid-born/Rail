using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rail.Api.Migrations
{
    /// <inheritdoc />
    public partial class MoveNoticesToAppSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "app");

            migrationBuilder.RenameTable(
                name: "Notices",
                schema: "AppMessaging",
                newName: "Notices",
                newSchema: "app");

            migrationBuilder.RenameTable(
                name: "NoticeRecipients",
                schema: "AppMessaging",
                newName: "NoticeRecipients",
                newSchema: "app");

            migrationBuilder.RenameTable(
                name: "NoticeDismissals",
                schema: "AppMessaging",
                newName: "NoticeDismissals",
                newSchema: "app");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "AppMessaging");

            migrationBuilder.RenameTable(
                name: "Notices",
                schema: "app",
                newName: "Notices",
                newSchema: "AppMessaging");

            migrationBuilder.RenameTable(
                name: "NoticeRecipients",
                schema: "app",
                newName: "NoticeRecipients",
                newSchema: "AppMessaging");

            migrationBuilder.RenameTable(
                name: "NoticeDismissals",
                schema: "app",
                newName: "NoticeDismissals",
                newSchema: "AppMessaging");
        }
    }
}
