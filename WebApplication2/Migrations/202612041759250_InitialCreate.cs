namespace WebApplication2.Migrations
{
    using System;
    using System.Collections.Generic;
    using System.Data.Entity.Infrastructure.Annotations;
    using System.Data.Entity.Migrations;
    
    public partial class InitialCreate : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.AppSettings",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        Key = c.String(nullable: false, maxLength: 100),
                        Value = c.String(maxLength: 500),
                        CreatedOn = c.DateTime(nullable: false),
                        CreatedBy = c.Guid(nullable: false),
                        ModifiedOn = c.DateTime(),
                        ModifiedBy = c.Guid(),
                        DeletedOn = c.DateTime(),
                        DeletedBy = c.Guid(),
                        IsDeleted = c.Boolean(nullable: false),
                    },
                annotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_AppSetting_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                })
                .PrimaryKey(t => t.Id);
            
            CreateTable(
                "dbo.Categories",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        NameEn = c.String(nullable: false, maxLength: 200),
                        NameAr = c.String(nullable: false, maxLength: 200),
                        Description = c.String(maxLength: 500),
                        CreatedOn = c.DateTime(nullable: false),
                        CreatedBy = c.Guid(nullable: false),
                        ModifiedOn = c.DateTime(),
                        ModifiedBy = c.Guid(),
                        DeletedOn = c.DateTime(),
                        DeletedBy = c.Guid(),
                        IsDeleted = c.Boolean(nullable: false),
                    },
                annotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Category_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                })
                .PrimaryKey(t => t.Id);
            
            CreateTable(
                "dbo.Products",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        NameEn = c.String(nullable: false, maxLength: 200),
                        NameAr = c.String(nullable: false, maxLength: 200),
                        CategoryId = c.Guid(nullable: false),
                        Price = c.Decimal(nullable: false, precision: 18, scale: 2),
                        CostPrice = c.Decimal(nullable: false, precision: 18, scale: 2),
                        StockQuantity = c.Int(nullable: false),
                        Description = c.String(maxLength: 500),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedOn = c.DateTime(nullable: false),
                        CreatedBy = c.Guid(nullable: false),
                        ModifiedOn = c.DateTime(),
                        ModifiedBy = c.Guid(),
                        DeletedOn = c.DateTime(),
                        DeletedBy = c.Guid(),
                        IsDeleted = c.Boolean(nullable: false),
                    },
                annotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Product_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Categories", t => t.CategoryId)
                .Index(t => t.CategoryId);
            
            CreateTable(
                "dbo.InvoiceItems",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        InvoiceId = c.Guid(nullable: false),
                        ProductId = c.Guid(nullable: false),
                        ProductName = c.String(nullable: false, maxLength: 200),
                        UnitPrice = c.Decimal(nullable: false, precision: 18, scale: 2),
                        UnitCost = c.Decimal(nullable: false, precision: 18, scale: 2),
                        Quantity = c.Int(nullable: false),
                        DiscountPct = c.Decimal(nullable: false, precision: 5, scale: 2),
                        DiscountAmt = c.Decimal(nullable: false, precision: 18, scale: 2),
                        LineTotal = c.Decimal(nullable: false, precision: 18, scale: 2),
                        CreatedOn = c.DateTime(nullable: false),
                        CreatedBy = c.Guid(nullable: false),
                        ModifiedOn = c.DateTime(),
                        ModifiedBy = c.Guid(),
                        DeletedOn = c.DateTime(),
                        DeletedBy = c.Guid(),
                        IsDeleted = c.Boolean(nullable: false),
                    },
                annotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_InvoiceItem_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Invoices", t => t.InvoiceId)
                .ForeignKey("dbo.Products", t => t.ProductId)
                .Index(t => t.InvoiceId)
                .Index(t => t.ProductId);
            
            CreateTable(
                "dbo.Invoices",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        InvoiceNumber = c.String(nullable: false, maxLength: 50),
                        CustomerId = c.Guid(nullable: false),
                        InvoiceDate = c.DateTime(nullable: false),
                        SubTotal = c.Decimal(nullable: false, precision: 18, scale: 2),
                        InvoiceDiscountPct = c.Decimal(nullable: false, precision: 5, scale: 2),
                        InvoiceDiscountAmt = c.Decimal(nullable: false, precision: 18, scale: 2),
                        TotalAmount = c.Decimal(nullable: false, precision: 18, scale: 2),
                        Notes = c.String(maxLength: 1000),
                        Status = c.String(maxLength: 50),
                        CreatedOn = c.DateTime(nullable: false),
                        CreatedBy = c.Guid(nullable: false),
                        ModifiedOn = c.DateTime(),
                        ModifiedBy = c.Guid(),
                        DeletedOn = c.DateTime(),
                        DeletedBy = c.Guid(),
                        IsDeleted = c.Boolean(nullable: false),
                    },
                annotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Invoice_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Customers", t => t.CustomerId)
                .Index(t => t.InvoiceNumber, unique: true, name: "IX_Invoices_InvoiceNumber")
                .Index(t => t.CustomerId);
            
            CreateTable(
                "dbo.Customers",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        FullName = c.String(nullable: false, maxLength: 200),
                        Phone = c.String(nullable: false, maxLength: 50),
                        Email = c.String(maxLength: 200),
                        Address = c.String(maxLength: 500),
                        CreatedOn = c.DateTime(nullable: false),
                        CreatedBy = c.Guid(nullable: false),
                        ModifiedOn = c.DateTime(),
                        ModifiedBy = c.Guid(),
                        DeletedOn = c.DateTime(),
                        DeletedBy = c.Guid(),
                        IsDeleted = c.Boolean(nullable: false),
                    },
                annotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Customer_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                })
                .PrimaryKey(t => t.Id);
            
            CreateTable(
                "dbo.ConcurrentSessions",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        UserId = c.Guid(nullable: false),
                        SessionToken = c.String(nullable: false, maxLength: 500),
                        LoginTime = c.DateTime(nullable: false),
                        LastActivity = c.DateTime(nullable: false),
                        DeviceInfo = c.String(maxLength: 500),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Users", t => t.UserId, cascadeDelete: true)
                .Index(t => t.UserId);
            
            CreateTable(
                "dbo.Users",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        Username = c.String(nullable: false, maxLength: 100),
                        PasswordEncrypted = c.String(nullable: false, maxLength: 500),
                        FullName = c.String(nullable: false, maxLength: 200),
                        Email = c.String(maxLength: 200),
                        IsActive = c.Boolean(nullable: false),
                        RoleId = c.Guid(nullable: false),
                        CreatedOn = c.DateTime(nullable: false),
                        CreatedBy = c.Guid(nullable: false),
                        ModifiedOn = c.DateTime(),
                        ModifiedBy = c.Guid(),
                        DeletedOn = c.DateTime(),
                        DeletedBy = c.Guid(),
                        IsDeleted = c.Boolean(nullable: false),
                    },
                annotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_User_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Roles", t => t.RoleId)
                .Index(t => t.RoleId);
            
            CreateTable(
                "dbo.Roles",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        NameEn = c.String(nullable: false, maxLength: 100),
                        NameAr = c.String(nullable: false, maxLength: 100),
                        Description = c.String(maxLength: 300),
                        IsSystem = c.Boolean(nullable: false),
                        CreatedOn = c.DateTime(nullable: false),
                        CreatedBy = c.Guid(nullable: false),
                        ModifiedOn = c.DateTime(),
                        ModifiedBy = c.Guid(),
                        DeletedOn = c.DateTime(),
                        DeletedBy = c.Guid(),
                        IsDeleted = c.Boolean(nullable: false),
                    },
                annotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Role_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                })
                .PrimaryKey(t => t.Id);
            
            CreateTable(
                "dbo.RolePermissions",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        RoleId = c.Guid(nullable: false),
                        Permission = c.String(nullable: false, maxLength: 100),
                        CreatedOn = c.DateTime(nullable: false),
                        CreatedBy = c.Guid(nullable: false),
                        ModifiedOn = c.DateTime(),
                        ModifiedBy = c.Guid(),
                        DeletedOn = c.DateTime(),
                        DeletedBy = c.Guid(),
                        IsDeleted = c.Boolean(nullable: false),
                    },
                annotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_RolePermission_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Roles", t => t.RoleId)
                .Index(t => t.RoleId);

            // "Unique" applies to live rows only, so a deleted name, phone or permission can be used again.
            // EF 6 can't describe a filtered index, so these are plain SQL.
            UniqueAmongLiveRows("Users", "Username");
            UniqueAmongLiveRows("Roles", "NameEn");
            UniqueAmongLiveRows("Roles", "NameAr");
            UniqueAmongLiveRows("RolePermissions", "RoleId", "Permission");
            UniqueAmongLiveRows("Categories", "NameEn");
            UniqueAmongLiveRows("Customers", "Phone");
            UniqueAmongLiveRows("AppSettings", "Key");
        }

        // dropped together with their tables
        private void UniqueAmongLiveRows(string table, params string[] columns)
        {
            Sql(string.Format("CREATE UNIQUE INDEX [UX_{0}_{1}] ON [dbo].[{0}] ([{2}]) WHERE [IsDeleted] = 0",
                table, string.Join("_", columns), string.Join("], [", columns)));
        }
        
        public override void Down()
        {
            DropForeignKey("dbo.ConcurrentSessions", "UserId", "dbo.Users");
            DropForeignKey("dbo.Users", "RoleId", "dbo.Roles");
            DropForeignKey("dbo.RolePermissions", "RoleId", "dbo.Roles");
            DropForeignKey("dbo.InvoiceItems", "ProductId", "dbo.Products");
            DropForeignKey("dbo.InvoiceItems", "InvoiceId", "dbo.Invoices");
            DropForeignKey("dbo.Invoices", "CustomerId", "dbo.Customers");
            DropForeignKey("dbo.Products", "CategoryId", "dbo.Categories");
            DropIndex("dbo.RolePermissions", new[] { "RoleId" });
            DropIndex("dbo.Users", new[] { "RoleId" });
            DropIndex("dbo.ConcurrentSessions", new[] { "UserId" });
            DropIndex("dbo.Invoices", new[] { "CustomerId" });
            DropIndex("dbo.Invoices", "IX_Invoices_InvoiceNumber");
            DropIndex("dbo.InvoiceItems", new[] { "ProductId" });
            DropIndex("dbo.InvoiceItems", new[] { "InvoiceId" });
            DropIndex("dbo.Products", new[] { "CategoryId" });
            DropTable("dbo.RolePermissions",
                removedAnnotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_RolePermission_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                });
            DropTable("dbo.Roles",
                removedAnnotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Role_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                });
            DropTable("dbo.Users",
                removedAnnotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_User_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                });
            DropTable("dbo.ConcurrentSessions");
            DropTable("dbo.Customers",
                removedAnnotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Customer_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                });
            DropTable("dbo.Invoices",
                removedAnnotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Invoice_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                });
            DropTable("dbo.InvoiceItems",
                removedAnnotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_InvoiceItem_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                });
            DropTable("dbo.Products",
                removedAnnotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Product_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                });
            DropTable("dbo.Categories",
                removedAnnotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_Category_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                });
            DropTable("dbo.AppSettings",
                removedAnnotations: new Dictionary<string, object>
                {
                    { "DynamicFilter_AppSetting_SoftDelete", "EntityFramework.DynamicFilters.DynamicFilterDefinition" },
                });
        }
    }
}
