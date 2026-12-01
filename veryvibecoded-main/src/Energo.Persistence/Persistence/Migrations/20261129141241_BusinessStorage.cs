using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BusinessStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "calculation");

            migrationBuilder.EnsureSchema(
                name: "analytics");

            migrationBuilder.EnsureSchema(
                name: "registry");

            migrationBuilder.EnsureSchema(
                name: "customization");

            migrationBuilder.EnsureSchema(
                name: "maintenance");

            migrationBuilder.EnsureSchema(
                name: "metering");

            migrationBuilder.EnsureSchema(
                name: "automation");

            migrationBuilder.CreateTable(
                name: "audit_entry",
                schema: "exchange",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EntityType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_entry", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "background_job",
                schema: "exchange",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    Progress = table.Column<int>(type: "integer", nullable: false),
                    CanCancel = table.Column<bool>(type: "boolean", nullable: false),
                    ResultId = table.Column<Guid>(type: "uuid", nullable: true),
                    ErrorCode = table.Column<string>(type: "text", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_background_job", x => x.Id);
                    table.CheckConstraint("ck_background_job_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "calculation_snapshot",
                schema: "calculation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Provenance = table.Column<string>(type: "jsonb", nullable: false),
                    Consumption = table.Column<string>(type: "jsonb", nullable: false),
                    Costs = table.Column<string>(type: "jsonb", nullable: false),
                    Published = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_calculation_snapshot", x => x.Id);
                    table.CheckConstraint("ck_calculation_snapshot_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "catalog_item",
                schema: "customization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_item", x => x.Id);
                    table.CheckConstraint("ck_catalog_item_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "contractor",
                schema: "maintenance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Contact = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contractor", x => x.Id);
                    table.CheckConstraint("ck_contractor_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "entity_schema",
                schema: "customization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    SchemaVersion = table.Column<int>(type: "integer", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    Fields = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_entity_schema", x => x.Id);
                    table.CheckConstraint("ck_entity_schema_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "external_identifier",
                schema: "exchange",
                columns: table => new
                {
                    Source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    EntityType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ExternalValue = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_external_identifier", x => new { x.Source, x.EntityType, x.ExternalValue });
                });

            migrationBuilder.CreateTable(
                name: "idempotency",
                schema: "exchange",
                columns: table => new
                {
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperationId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    StatusCode = table.Column<int>(type: "integer", nullable: false),
                    ResponseJson = table.Column<string>(type: "jsonb", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_idempotency", x => new { x.SubjectId, x.OperationId, x.Key });
                });

            migrationBuilder.CreateTable(
                name: "inbox_entry",
                schema: "exchange",
                columns: table => new
                {
                    Consumer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inbox_entry", x => new { x.Consumer, x.EventId });
                });

            migrationBuilder.CreateTable(
                name: "notification",
                schema: "maintenance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    RelatedEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Message = table.Column<string>(type: "text", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification", x => x.Id);
                    table.CheckConstraint("ck_notification_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "period_observation",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Revisions = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_period_observation", x => x.Id);
                    table.CheckConstraint("ck_period_observation_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "region",
                schema: "registry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_region", x => x.Id);
                    table.CheckConstraint("ck_region_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "resource_definition",
                schema: "customization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    BaseUnit = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resource_definition", x => x.Id);
                    table.CheckConstraint("ck_resource_definition_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "role_assignment",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<int>(type: "integer", nullable: false),
                    Scope = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_assignment", x => x.Id);
                    table.CheckConstraint("ck_role_assignment_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "script_definition",
                schema: "automation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "text", nullable: false),
                    LanguageVersion = table.Column<string>(type: "text", nullable: false),
                    HostApiVersion = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    EntryPoints = table.Column<string>(type: "jsonb", nullable: false),
                    QueryIds = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_script_definition", x => x.Id);
                    table.CheckConstraint("ck_script_definition_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "tariff",
                schema: "calculation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Rates = table.Column<string>(type: "jsonb", nullable: false),
                    Published = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tariff", x => x.Id);
                    table.CheckConstraint("ck_tariff_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "workflow_definition",
                schema: "automation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    States = table.Column<string>(type: "jsonb", nullable: false),
                    Transitions = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workflow_definition", x => x.Id);
                    table.CheckConstraint("ck_workflow_definition_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "branch",
                schema: "registry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Address = table.Column<string>(type: "jsonb", nullable: false),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Floors = table.Column<int>(type: "integer", nullable: false),
                    ResponsibleUserIds = table.Column<string>(type: "jsonb", nullable: false),
                    PhotoFileIds = table.Column<string>(type: "jsonb", nullable: false),
                    DocumentFileIds = table.Column<string>(type: "jsonb", nullable: false),
                    Parameters = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_branch", x => x.Id);
                    table.CheckConstraint("ck_branch_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_branch_catalog_item_TypeId",
                        column: x => x.TypeId,
                        principalSchema: "customization",
                        principalTable: "catalog_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "custom_record",
                schema: "customization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    SchemaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Scope = table.Column<string>(type: "jsonb", nullable: false),
                    Values = table.Column<string>(type: "jsonb", nullable: false),
                    MigrationHistory = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_custom_record", x => x.Id);
                    table.CheckConstraint("ck_custom_record_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_custom_record_entity_schema_SchemaId",
                        column: x => x.SchemaId,
                        principalSchema: "customization",
                        principalTable: "entity_schema",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "meter",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SerialNumber = table.Column<string>(type: "text", nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Registers = table.Column<string>(type: "jsonb", nullable: false),
                    Verifications = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_meter", x => x.Id);
                    table.CheckConstraint("ck_meter_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_meter_resource_definition_ResourceId",
                        column: x => x.ResourceId,
                        principalSchema: "customization",
                        principalTable: "resource_definition",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "metering_point",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Purpose = table.Column<int>(type: "integer", nullable: false),
                    BranchIds = table.Column<string>(type: "jsonb", nullable: false),
                    Source = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_metering_point", x => x.Id);
                    table.CheckConstraint("ck_metering_point_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_metering_point_metering_point_ParentId",
                        column: x => x.ParentId,
                        principalSchema: "metering",
                        principalTable: "metering_point",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_metering_point_resource_definition_ResourceId",
                        column: x => x.ResourceId,
                        principalSchema: "customization",
                        principalTable: "resource_definition",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "anomaly",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleCode = table.Column<string>(type: "text", nullable: false),
                    Evaluation = table.Column<string>(type: "jsonb", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_anomaly", x => x.Id);
                    table.CheckConstraint("ck_anomaly_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_anomaly_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_anomaly_calculation_snapshot_SnapshotId",
                        column: x => x.SnapshotId,
                        principalSchema: "calculation",
                        principalTable: "calculation_snapshot",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "budget",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<string>(type: "jsonb", nullable: false),
                    AmountRubles = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_budget", x => x.Id);
                    table.CheckConstraint("ck_budget_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_budget_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_budget_resource_definition_ResourceId",
                        column: x => x.ResourceId,
                        principalSchema: "customization",
                        principalTable: "resource_definition",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "maintenance_plan",
                schema: "maintenance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Schedule = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_maintenance_plan", x => x.Id);
                    table.CheckConstraint("ck_maintenance_plan_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_maintenance_plan_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "recommendation",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    CalculationSnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Explanation = table.Column<string>(type: "text", nullable: false),
                    Estimate = table.Column<string>(type: "jsonb", nullable: false),
                    EvidenceIds = table.Column<string>(type: "jsonb", nullable: false),
                    ExclusionGroup = table.Column<string>(type: "text", nullable: true),
                    State = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recommendation", x => x.Id);
                    table.CheckConstraint("ck_recommendation_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_recommendation_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_recommendation_calculation_snapshot_CalculationSnapshotId",
                        column: x => x.CalculationSnapshotId,
                        principalSchema: "calculation",
                        principalTable: "calculation_snapshot",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "space",
                schema: "registry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Floor = table.Column<int>(type: "integer", nullable: false),
                    Area = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_space", x => x.Id);
                    table.CheckConstraint("ck_space_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_space_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stored_file",
                schema: "exchange",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    MediaType = table.Column<string>(type: "text", nullable: false),
                    Length = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    RejectionReason = table.Column<string>(type: "text", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stored_file", x => x.Id);
                    table.CheckConstraint("ck_stored_file_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_stored_file_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "workflow_instance",
                schema: "automation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    LastActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workflow_instance", x => x.Id);
                    table.CheckConstraint("ck_workflow_instance_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_workflow_instance_custom_record_RecordId",
                        column: x => x.RecordId,
                        principalSchema: "customization",
                        principalTable: "custom_record",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_workflow_instance_workflow_definition_DefinitionId",
                        column: x => x.DefinitionId,
                        principalSchema: "automation",
                        principalTable: "workflow_definition",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "allocation_rule",
                schema: "calculation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EffectiveTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PointId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<string>(type: "jsonb", nullable: false),
                    Method = table.Column<int>(type: "integer", nullable: false),
                    Recipients = table.Column<string>(type: "jsonb", nullable: false),
                    Published = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocation_rule", x => x.Id);
                    table.CheckConstraint("ck_allocation_rule_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_allocation_rule_metering_point_PointId",
                        column: x => x.PointId,
                        principalSchema: "metering",
                        principalTable: "metering_point",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "installation",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EffectiveTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    MeterId = table.Column<Guid>(type: "uuid", nullable: false),
                    PointId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<string>(type: "jsonb", nullable: false),
                    Coefficient = table.Column<string>(type: "jsonb", nullable: false),
                    InitialValues = table.Column<string>(type: "jsonb", nullable: false),
                    FinalValues = table.Column<string>(type: "jsonb", nullable: true),
                    RegisterEvents = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_installation", x => x.Id);
                    table.CheckConstraint("ck_installation_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_installation_meter_MeterId",
                        column: x => x.MeterId,
                        principalSchema: "metering",
                        principalTable: "meter",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_installation_metering_point_PointId",
                        column: x => x.PointId,
                        principalSchema: "metering",
                        principalTable: "metering_point",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tariff_assignment",
                schema: "calculation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PointId = table.Column<Guid>(type: "uuid", nullable: false),
                    TariffId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Zone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EffectiveTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tariff_assignment", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tariff_assignment_metering_point_PointId",
                        column: x => x.PointId,
                        principalSchema: "metering",
                        principalTable: "metering_point",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tariff_assignment_resource_definition_ResourceId",
                        column: x => x.ResourceId,
                        principalSchema: "customization",
                        principalTable: "resource_definition",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tariff_assignment_tariff_TariffId",
                        column: x => x.TariffId,
                        principalSchema: "calculation",
                        principalTable: "tariff",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "work_order",
                schema: "maintenance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: true),
                    OccurrenceKey = table.Column<string>(type: "text", nullable: true),
                    Title = table.Column<string>(type: "text", nullable: false),
                    AssigneeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractorId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    AcceptedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    PlannedCost = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: true),
                    ActualCost = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: true),
                    Attachments = table.Column<string>(type: "jsonb", nullable: false),
                    Checklist = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_order", x => x.Id);
                    table.CheckConstraint("ck_work_order_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_work_order_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_work_order_contractor_ContractorId",
                        column: x => x.ContractorId,
                        principalSchema: "maintenance",
                        principalTable: "contractor",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_work_order_maintenance_plan_PlanId",
                        column: x => x.PlanId,
                        principalSchema: "maintenance",
                        principalTable: "maintenance_plan",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "saving_initiative",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecommendationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Expected = table.Column<string>(type: "jsonb", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    ActualInvestment = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: true),
                    Assessment = table.Column<string>(type: "jsonb", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_saving_initiative", x => x.Id);
                    table.CheckConstraint("ck_saving_initiative_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_saving_initiative_recommendation_RecommendationId",
                        column: x => x.RecommendationId,
                        principalSchema: "analytics",
                        principalTable: "recommendation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "equipment",
                schema: "registry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    SpaceId = table.Column<Guid>(type: "uuid", nullable: true),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    SerialNumber = table.Column<string>(type: "text", nullable: true),
                    InstalledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipment", x => x.Id);
                    table.CheckConstraint("ck_equipment_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_equipment_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_equipment_catalog_item_TypeId",
                        column: x => x.TypeId,
                        principalSchema: "customization",
                        principalTable: "catalog_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_equipment_space_SpaceId",
                        column: x => x.SpaceId,
                        principalSchema: "registry",
                        principalTable: "space",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "floor_plan",
                schema: "registry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Markers = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_floor_plan", x => x.Id);
                    table.CheckConstraint("ck_floor_plan_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_floor_plan_branch_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "registry",
                        principalTable: "branch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_floor_plan_stored_file_FileId",
                        column: x => x.FileId,
                        principalSchema: "exchange",
                        principalTable: "stored_file",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_batch",
                schema: "exchange",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    PreviewInputVersion = table.Column<long>(type: "bigint", nullable: true),
                    PreviewId = table.Column<Guid>(type: "uuid", nullable: true),
                    Rows = table.Column<string>(type: "jsonb", nullable: false),
                    CommittedRows = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_batch", x => x.Id);
                    table.CheckConstraint("ck_import_batch_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_import_batch_stored_file_FileId",
                        column: x => x.FileId,
                        principalSchema: "exchange",
                        principalTable: "stored_file",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "recognition_draft",
                schema: "exchange",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Fields = table.Column<string>(type: "jsonb", nullable: false),
                    ConfirmedValues = table.Column<string>(type: "jsonb", nullable: true),
                    ConfirmedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recognition_draft", x => x.Id);
                    table.CheckConstraint("ck_recognition_draft_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_recognition_draft_stored_file_FileId",
                        column: x => x.FileId,
                        principalSchema: "exchange",
                        principalTable: "stored_file",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "installed_register",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InstallationId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_installed_register", x => x.Id);
                    table.UniqueConstraint("AK_installed_register_Id_InstallationId", x => new { x.Id, x.InstallationId });
                    table.ForeignKey(
                        name: "FK_installed_register_installation_InstallationId",
                        column: x => x.InstallationId,
                        principalSchema: "metering",
                        principalTable: "installation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reading",
                schema: "metering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AcceptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AcceptedValue = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: true),
                    InstallationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegisterId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstallationPeriod = table.Column<string>(type: "jsonb", nullable: false),
                    Revisions = table.Column<string>(type: "jsonb", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reading", x => x.Id);
                    table.CheckConstraint("ck_reading_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_reading_installation_InstallationId",
                        column: x => x.InstallationId,
                        principalSchema: "metering",
                        principalTable: "installation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_reading_installed_register_RegisterId_InstallationId",
                        columns: x => new { x.RegisterId, x.InstallationId },
                        principalSchema: "metering",
                        principalTable: "installed_register",
                        principalColumns: new[] { "Id", "InstallationId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_allocation_rule_PointId",
                schema: "calculation",
                table: "allocation_rule",
                column: "PointId");

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_BranchId",
                schema: "analytics",
                table: "anomaly",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_SnapshotId",
                schema: "analytics",
                table: "anomaly",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_entry_EntityType_EntityId_Version",
                schema: "exchange",
                table: "audit_entry",
                columns: new[] { "EntityType", "EntityId", "Version" });

            migrationBuilder.CreateIndex(
                name: "IX_background_job_ResultId",
                schema: "exchange",
                table: "background_job",
                column: "ResultId");

            migrationBuilder.CreateIndex(
                name: "IX_background_job_SubjectId",
                schema: "exchange",
                table: "background_job",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_branch_Code",
                schema: "registry",
                table: "branch",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_branch_TypeId",
                schema: "registry",
                table: "branch",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_budget_BranchId",
                schema: "analytics",
                table: "budget",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_budget_ResourceId",
                schema: "analytics",
                table: "budget",
                column: "ResourceId");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_item_CatalogId",
                schema: "customization",
                table: "catalog_item",
                column: "CatalogId");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_item_CatalogId_Code",
                schema: "customization",
                table: "catalog_item",
                columns: new[] { "CatalogId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_custom_record_SchemaId",
                schema: "customization",
                table: "custom_record",
                column: "SchemaId");

            migrationBuilder.CreateIndex(
                name: "IX_custom_record_TypeId",
                schema: "customization",
                table: "custom_record",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_entity_schema_TypeId",
                schema: "customization",
                table: "entity_schema",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_entity_schema_TypeId_SchemaVersion",
                schema: "customization",
                table: "entity_schema",
                columns: new[] { "TypeId", "SchemaVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_equipment_BranchId",
                schema: "registry",
                table: "equipment",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_SpaceId",
                schema: "registry",
                table: "equipment",
                column: "SpaceId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_TypeId",
                schema: "registry",
                table: "equipment",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_external_identifier_EntityType_EntityId",
                schema: "exchange",
                table: "external_identifier",
                columns: new[] { "EntityType", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_floor_plan_BranchId",
                schema: "registry",
                table: "floor_plan",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_floor_plan_FileId",
                schema: "registry",
                table: "floor_plan",
                column: "FileId");

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_ExpiresAt",
                schema: "exchange",
                table: "idempotency",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_import_batch_FileId",
                schema: "exchange",
                table: "import_batch",
                column: "FileId");

            migrationBuilder.CreateIndex(
                name: "IX_import_batch_PreviewId",
                schema: "exchange",
                table: "import_batch",
                column: "PreviewId");

            migrationBuilder.CreateIndex(
                name: "IX_installation_MeterId",
                schema: "metering",
                table: "installation",
                column: "MeterId");

            migrationBuilder.CreateIndex(
                name: "IX_installation_PointId",
                schema: "metering",
                table: "installation",
                column: "PointId");

            migrationBuilder.CreateIndex(
                name: "IX_installed_register_InstallationId",
                schema: "metering",
                table: "installed_register",
                column: "InstallationId");

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_plan_BranchId",
                schema: "maintenance",
                table: "maintenance_plan",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_meter_ResourceId",
                schema: "metering",
                table: "meter",
                column: "ResourceId");

            migrationBuilder.CreateIndex(
                name: "IX_metering_point_ParentId",
                schema: "metering",
                table: "metering_point",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_metering_point_ResourceId",
                schema: "metering",
                table: "metering_point",
                column: "ResourceId");

            migrationBuilder.CreateIndex(
                name: "IX_notification_RecipientId",
                schema: "maintenance",
                table: "notification",
                column: "RecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_notification_RelatedEntityId",
                schema: "maintenance",
                table: "notification",
                column: "RelatedEntityId");

            migrationBuilder.CreateIndex(
                name: "IX_period_observation_OwnerId",
                schema: "metering",
                table: "period_observation",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_period_observation_UnitId",
                schema: "metering",
                table: "period_observation",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_reading_InstallationId",
                schema: "metering",
                table: "reading",
                column: "InstallationId");

            migrationBuilder.CreateIndex(
                name: "IX_reading_RegisterId",
                schema: "metering",
                table: "reading",
                column: "RegisterId");

            migrationBuilder.CreateIndex(
                name: "IX_reading_RegisterId_AcceptedAt",
                schema: "metering",
                table: "reading",
                columns: new[] { "RegisterId", "AcceptedAt" },
                unique: true,
                filter: "\"AcceptedAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_reading_RegisterId_InstallationId",
                schema: "metering",
                table: "reading",
                columns: new[] { "RegisterId", "InstallationId" });

            migrationBuilder.CreateIndex(
                name: "IX_recognition_draft_FileId",
                schema: "exchange",
                table: "recognition_draft",
                column: "FileId");

            migrationBuilder.CreateIndex(
                name: "IX_recommendation_BranchId",
                schema: "analytics",
                table: "recommendation",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_recommendation_CalculationSnapshotId",
                schema: "analytics",
                table: "recommendation",
                column: "CalculationSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_region_Code",
                schema: "registry",
                table: "region",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_resource_definition_Code",
                schema: "customization",
                table: "resource_definition",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_role_assignment_UserId",
                schema: "access",
                table: "role_assignment",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_saving_initiative_RecommendationId",
                schema: "analytics",
                table: "saving_initiative",
                column: "RecommendationId");

            migrationBuilder.CreateIndex(
                name: "IX_space_BranchId",
                schema: "registry",
                table: "space",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_stored_file_BranchId",
                schema: "exchange",
                table: "stored_file",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_stored_file_OwnerId",
                schema: "exchange",
                table: "stored_file",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_tariff_assignment_PointId",
                schema: "calculation",
                table: "tariff_assignment",
                column: "PointId");

            migrationBuilder.CreateIndex(
                name: "IX_tariff_assignment_ResourceId",
                schema: "calculation",
                table: "tariff_assignment",
                column: "ResourceId");

            migrationBuilder.CreateIndex(
                name: "IX_tariff_assignment_TariffId",
                schema: "calculation",
                table: "tariff_assignment",
                column: "TariffId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_AssigneeId",
                schema: "maintenance",
                table: "work_order",
                column: "AssigneeId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_BranchId",
                schema: "maintenance",
                table: "work_order",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_ContractorId",
                schema: "maintenance",
                table: "work_order",
                column: "ContractorId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_PlanId",
                schema: "maintenance",
                table: "work_order",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_PlanId_OccurrenceKey",
                schema: "maintenance",
                table: "work_order",
                columns: new[] { "PlanId", "OccurrenceKey" },
                unique: true,
                filter: "\"PlanId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_WorkTypeId",
                schema: "maintenance",
                table: "work_order",
                column: "WorkTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_definition_TypeId",
                schema: "automation",
                table: "workflow_definition",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instance_DefinitionId",
                schema: "automation",
                table: "workflow_instance",
                column: "DefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instance_LastActorId",
                schema: "automation",
                table: "workflow_instance",
                column: "LastActorId");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instance_RecordId",
                schema: "automation",
                table: "workflow_instance",
                column: "RecordId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instance_TypeId",
                schema: "automation",
                table: "workflow_instance",
                column: "TypeId");

            // EF Core does not scaffold PostgreSQL exclusion constraints.
            migrationBuilder.Sql("""
                ALTER TABLE metering.installation
                    ADD CONSTRAINT ck_installation_effective_period
                        CHECK ("EffectiveTo" IS NULL OR "EffectiveFrom" < "EffectiveTo"),
                    ADD CONSTRAINT ex_installation_meter_period
                        EXCLUDE USING gist ("MeterId" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&),
                    ADD CONSTRAINT ex_installation_point_period
                        EXCLUDE USING gist ("PointId" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&);

                ALTER TABLE calculation.tariff_assignment
                    ADD CONSTRAINT ck_tariff_assignment_effective_period
                        CHECK ("EffectiveTo" IS NULL OR "EffectiveFrom" < "EffectiveTo"),
                    ADD CONSTRAINT ex_tariff_assignment_point_zone_period
                        EXCLUDE USING gist ("PointId" WITH =, "Zone" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&);

                ALTER TABLE calculation.allocation_rule
                    ADD CONSTRAINT ck_allocation_rule_effective_period
                        CHECK ("EffectiveTo" IS NULL OR "EffectiveFrom" < "EffectiveTo"),
                    ADD CONSTRAINT ex_allocation_rule_point_period
                        EXCLUDE USING gist ("PointId" WITH =, tstzrange("EffectiveFrom", "EffectiveTo", '[)') WITH &&)
                        WHERE ("Published" AND NOT "Archived");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "allocation_rule",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "anomaly",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "audit_entry",
                schema: "exchange");

            migrationBuilder.DropTable(
                name: "background_job",
                schema: "exchange");

            migrationBuilder.DropTable(
                name: "budget",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "equipment",
                schema: "registry");

            migrationBuilder.DropTable(
                name: "external_identifier",
                schema: "exchange");

            migrationBuilder.DropTable(
                name: "floor_plan",
                schema: "registry");

            migrationBuilder.DropTable(
                name: "idempotency",
                schema: "exchange");

            migrationBuilder.DropTable(
                name: "import_batch",
                schema: "exchange");

            migrationBuilder.DropTable(
                name: "inbox_entry",
                schema: "exchange");

            migrationBuilder.DropTable(
                name: "notification",
                schema: "maintenance");

            migrationBuilder.DropTable(
                name: "period_observation",
                schema: "metering");

            migrationBuilder.DropTable(
                name: "reading",
                schema: "metering");

            migrationBuilder.DropTable(
                name: "recognition_draft",
                schema: "exchange");

            migrationBuilder.DropTable(
                name: "region",
                schema: "registry");

            migrationBuilder.DropTable(
                name: "role_assignment",
                schema: "access");

            migrationBuilder.DropTable(
                name: "saving_initiative",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "script_definition",
                schema: "automation");

            migrationBuilder.DropTable(
                name: "tariff_assignment",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "work_order",
                schema: "maintenance");

            migrationBuilder.DropTable(
                name: "workflow_instance",
                schema: "automation");

            migrationBuilder.DropTable(
                name: "space",
                schema: "registry");

            migrationBuilder.DropTable(
                name: "installed_register",
                schema: "metering");

            migrationBuilder.DropTable(
                name: "stored_file",
                schema: "exchange");

            migrationBuilder.DropTable(
                name: "recommendation",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "tariff",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "contractor",
                schema: "maintenance");

            migrationBuilder.DropTable(
                name: "maintenance_plan",
                schema: "maintenance");

            migrationBuilder.DropTable(
                name: "custom_record",
                schema: "customization");

            migrationBuilder.DropTable(
                name: "workflow_definition",
                schema: "automation");

            migrationBuilder.DropTable(
                name: "installation",
                schema: "metering");

            migrationBuilder.DropTable(
                name: "calculation_snapshot",
                schema: "calculation");

            migrationBuilder.DropTable(
                name: "branch",
                schema: "registry");

            migrationBuilder.DropTable(
                name: "entity_schema",
                schema: "customization");

            migrationBuilder.DropTable(
                name: "meter",
                schema: "metering");

            migrationBuilder.DropTable(
                name: "metering_point",
                schema: "metering");

            migrationBuilder.DropTable(
                name: "catalog_item",
                schema: "customization");

            migrationBuilder.DropTable(
                name: "resource_definition",
                schema: "customization");
        }
    }
}
