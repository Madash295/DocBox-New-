using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocBox.Migrations
{
    /// <inheritdoc />
    public partial class AddFileVersionContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AccessType",
                columns: table => new
                {
                    AccessTypeID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AccessName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    RequiresTimeRestriction = table.Column<bool>(type: "bit", nullable: true, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__AccessTy__50AA73FACA192FE6", x => x.AccessTypeID);
                });

            migrationBuilder.CreateTable(
                name: "Companies",
                columns: table => new
                {
                    CompanyID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyName = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    CompanyRepository = table.Column<string>(type: "varchar(255)", unicode: false, maxLength: 255, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true, defaultValueSql: "(getdate())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__Companie__2D971C4C7EEA2FFA", x => x.CompanyID);
                });

            migrationBuilder.CreateTable(
                name: "OtpRecords",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Email = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    Otp = table.Column<string>(type: "nvarchar(6)", maxLength: 6, nullable: false),
                    ExpiryTime = table.Column<DateTime>(type: "datetime", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__OtpRecor__3214EC077F2D40D5", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    UserID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Username = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    PasswordHash = table.Column<string>(type: "varchar(255)", unicode: false, maxLength: 255, nullable: false),
                    Email = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    Role = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    CompanyID = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true, defaultValueSql: "(getdate())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__Users__1788CCAC5A1217A5", x => x.UserID);
                    table.ForeignKey(
                        name: "FK__Users__CompanyID__4CA06362",
                        column: x => x.CompanyID,
                        principalTable: "Companies",
                        principalColumn: "CompanyID");
                });

            migrationBuilder.CreateTable(
                name: "FileSharing",
                columns: table => new
                {
                    FileSharingID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FilePath = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OwnerUserID = table.Column<int>(type: "int", nullable: false),
                    SharedWithUserID = table.Column<int>(type: "int", nullable: false),
                    ExpirationTime = table.Column<DateTime>(type: "datetime", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true, defaultValueSql: "(getdate())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__FileShar__BDEBD00097E62126", x => x.FileSharingID);
                    table.ForeignKey(
                        name: "FK__FileShari__Owner__25518C17",
                        column: x => x.OwnerUserID,
                        principalTable: "Users",
                        principalColumn: "UserID");
                    table.ForeignKey(
                        name: "FK__FileShari__Share__2645B050",
                        column: x => x.SharedWithUserID,
                        principalTable: "Users",
                        principalColumn: "UserID");
                });

            migrationBuilder.CreateTable(
                name: "FileVersions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FilePath = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Created = table.Column<DateTime>(type: "datetime", nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__FileVers__3214EC072A452F12", x => x.Id);
                    table.ForeignKey(
                        name: "FK_User",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "UserID");
                });

            migrationBuilder.CreateTable(
                name: "FileAccessControl",
                columns: table => new
                {
                    AccessControlID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FileSharingID = table.Column<int>(type: "int", nullable: false),
                    AccessTypeID = table.Column<int>(type: "int", nullable: false),
                    IsAllowed = table.Column<bool>(type: "bit", nullable: false),
                    StartTime = table.Column<DateTime>(type: "datetime", nullable: true),
                    EndTime = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__FileAcce__EDBD58B2D2A9D83E", x => x.AccessControlID);
                    table.ForeignKey(
                        name: "FK__FileAcces__Acces__2DE6D218",
                        column: x => x.AccessTypeID,
                        principalTable: "AccessType",
                        principalColumn: "AccessTypeID");
                    table.ForeignKey(
                        name: "FK__FileAcces__FileS__2CF2ADDF",
                        column: x => x.FileSharingID,
                        principalTable: "FileSharing",
                        principalColumn: "FileSharingID");
                });

            migrationBuilder.CreateIndex(
                name: "UQ__AccessTy__9D854BC5F61187C2",
                table: "AccessType",
                column: "AccessName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FileAccessControl_AccessTypeID",
                table: "FileAccessControl",
                column: "AccessTypeID");

            migrationBuilder.CreateIndex(
                name: "IX_FileAccessControl_FileSharingID",
                table: "FileAccessControl",
                column: "FileSharingID");

            migrationBuilder.CreateIndex(
                name: "IX_FileSharing_OwnerUserID",
                table: "FileSharing",
                column: "OwnerUserID");

            migrationBuilder.CreateIndex(
                name: "IX_FileSharing_SharedWithUserID",
                table: "FileSharing",
                column: "SharedWithUserID");

            migrationBuilder.CreateIndex(
                name: "IX_FileVersions_UserId",
                table: "FileVersions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Users_CompanyID",
                table: "Users",
                column: "CompanyID");

            migrationBuilder.CreateIndex(
                name: "UQ__Users__536C85E4C0E320FB",
                table: "Users",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ__Users__A9D1053486706793",
                table: "Users",
                column: "Email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FileAccessControl");

            migrationBuilder.DropTable(
                name: "FileVersions");

            migrationBuilder.DropTable(
                name: "OtpRecords");

            migrationBuilder.DropTable(
                name: "AccessType");

            migrationBuilder.DropTable(
                name: "FileSharing");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropTable(
                name: "Companies");
        }
    }
}
