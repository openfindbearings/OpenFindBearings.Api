using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFindBearings.Infrastructure.Persistence.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProductDomainAndOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Offers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceType = table.Column<int>(type: "integer", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    SellerType = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CoverImage = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    PriceMode = table.Column<int>(type: "integer", nullable: false),
                    CashPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    PointsPrice = table.Column<int>(type: "integer", nullable: true),
                    PointsDeductCap = table.Column<int>(type: "integer", nullable: true),
                    Stock = table.Column<int>(type: "integer", nullable: true),
                    Sellable = table.Column<bool>(type: "boolean", nullable: false),
                    SortWeight = table.Column<int>(type: "integer", nullable: false),
                    SourceUpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Offers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProductName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PointsSpent = table.Column<int>(type: "integer", nullable: false),
                    CashPaid = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    TargetRef = table.Column<Guid>(type: "uuid", nullable: true),
                    Remark = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    FulfilledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ShipStatus = table.Column<int>(type: "integer", nullable: false),
                    ReceiverName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ReceiverPhone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ReceiverAddress = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ShipTracking = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ShippedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductOrders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Products",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    Icon = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    OwnerMerchantId = table.Column<Guid>(type: "uuid", nullable: true),
                    IssuerType = table.Column<int>(type: "integer", nullable: false),
                    PriceMode = table.Column<int>(type: "integer", nullable: false),
                    PointsPrice = table.Column<int>(type: "integer", nullable: false),
                    CashPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    PointsDeductCap = table.Column<int>(type: "integer", nullable: true),
                    DurationHours = table.Column<int>(type: "integer", nullable: true),
                    TargetKind = table.Column<int>(type: "integer", nullable: true),
                    ServiceSpec = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Stock = table.Column<int>(type: "integer", nullable: false),
                    SoldCount = table.Column<int>(type: "integer", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    AuditState = table.Column<int>(type: "integer", nullable: false),
                    AuditRemark = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Products", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserBenefits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    BenefitType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetRef = table.Column<Guid>(type: "uuid", nullable: true),
                    StartAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RemainingCount = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserBenefits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Offers_Sellable_Kind_Sort",
                table: "Offers",
                columns: new[] { "Sellable", "Kind", "SortWeight" });

            migrationBuilder.CreateIndex(
                name: "UX_Offers_Source",
                table: "Offers",
                columns: new[] { "SourceType", "SourceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductOrders_Product",
                table: "ProductOrders",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductOrders_Ship_Shipped",
                table: "ProductOrders",
                columns: new[] { "ShipStatus", "ShippedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductOrders_User_Created",
                table: "ProductOrders",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_Kind_Enabled_Sort",
                table: "Products",
                columns: new[] { "Kind", "Enabled", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_Owner_Audit",
                table: "Products",
                columns: new[] { "OwnerMerchantId", "AuditState" });

            migrationBuilder.CreateIndex(
                name: "UX_Products_Key",
                table: "Products",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserBenefits_EndAt",
                table: "UserBenefits",
                column: "EndAt");

            migrationBuilder.CreateIndex(
                name: "IX_UserBenefits_User_Type",
                table: "UserBenefits",
                columns: new[] { "UserId", "BenefitType" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Offers");

            migrationBuilder.DropTable(
                name: "ProductOrders");

            migrationBuilder.DropTable(
                name: "Products");

            migrationBuilder.DropTable(
                name: "UserBenefits");
        }
    }
}
