namespace WebApplication2.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddRoles : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.Roles",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        NameEn = c.String(nullable: false, maxLength: 100),
                        NameAr = c.String(nullable: false, maxLength: 100),
                        Description = c.String(maxLength: 300),
                        IsSystem = c.Boolean(nullable: false),
                        CreatedAt = c.DateTime(nullable: false),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.NameEn, unique: true, name: "IX_Roles_NameEn");
            
            CreateTable(
                "dbo.RolePermissions",
                c => new
                    {
                        RoleId = c.Int(nullable: false),
                        Permission = c.String(nullable: false, maxLength: 100),
                    })
                .PrimaryKey(t => new { t.RoleId, t.Permission })
                .ForeignKey("dbo.Roles", t => t.RoleId, cascadeDelete: true)
                .Index(t => t.RoleId);
            
            // Ready-made roles with fixed ids (Role.AdministratorId / StoreManagerId / CashierId).
            // Administrator is a system role: it always has every permission, so it needs no rows here.
            Sql(@"
                SET IDENTITY_INSERT dbo.Roles ON;
                INSERT INTO dbo.Roles (Id, NameEn, NameAr, Description, IsSystem, CreatedAt) VALUES
                    (1, N'Administrator', N'مدير النظام', N'Full access to everything, including users, roles and settings.', 1, GETDATE()),
                    (2, N'Store Manager', N'مدير المتجر', N'Sales, catalog and all reports. No users, roles or settings.', 0, GETDATE()),
                    (3, N'Cashier', N'كاشير', N'Sell at the POS, create and look up invoices.', 0, GETDATE());
                SET IDENTITY_INSERT dbo.Roles OFF;");

            Sql(@"
                INSERT INTO dbo.RolePermissions (RoleId, Permission) VALUES
                    (2, N'dashboard.view'),
                    (2, N'pos.use'),
                    (2, N'invoices.create'),
                    (2, N'invoices.view'),
                    (2, N'invoices.cancel'),
                    (2, N'customers.view'),
                    (2, N'customers.manage'),
                    (2, N'products.view'),
                    (2, N'products.manage'),
                    (2, N'categories.view'),
                    (2, N'categories.manage'),
                    (2, N'reports.overview'),
                    (2, N'reports.bydate'),
                    (2, N'reports.byperiod'),
                    (2, N'reports.bycustomer'),
                    (2, N'reports.byproduct'),
                    (2, N'reports.bycategory'),
                    (2, N'reports.profit'),
                    (2, N'reports.inventory'),
                    (3, N'pos.use'),
                    (3, N'invoices.create'),
                    (3, N'invoices.view');");

            // Existing users become Administrators so nobody loses access, then the column becomes required
            AddColumn("dbo.Users", "RoleId", c => c.Int());
            Sql("UPDATE dbo.Users SET RoleId = 1");
            AlterColumn("dbo.Users", "RoleId", c => c.Int(nullable: false));
            CreateIndex("dbo.Users", "RoleId");
            AddForeignKey("dbo.Users", "RoleId", "dbo.Roles", "Id");
        }
        
        public override void Down()
        {
            DropForeignKey("dbo.Users", "RoleId", "dbo.Roles");
            DropForeignKey("dbo.RolePermissions", "RoleId", "dbo.Roles");
            DropIndex("dbo.RolePermissions", new[] { "RoleId" });
            DropIndex("dbo.Roles", "IX_Roles_NameEn");
            DropIndex("dbo.Users", new[] { "RoleId" });
            DropColumn("dbo.Users", "RoleId");
            DropTable("dbo.RolePermissions");
            DropTable("dbo.Roles");
        }
    }
}
