namespace WebApplication2.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddAuditLog : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.AuditLogs",
                c => new
                    {
                        Id = c.Guid(nullable: false),
                        OccurredOn = c.DateTime(nullable: false),
                        RequestId = c.Guid(nullable: false),
                        UserId = c.Guid(),
                        UserName = c.String(maxLength: 200),
                        Action = c.String(nullable: false, maxLength: 30),
                        EntityType = c.String(maxLength: 50),
                        EntityId = c.Guid(),
                        ParentType = c.String(maxLength: 50),
                        ParentId = c.Guid(),
                        Label = c.String(maxLength: 300),
                        Changes = c.String(),
                        IpAddress = c.String(maxLength: 64),
                        Browser = c.String(maxLength: 500),
                        Url = c.String(maxLength: 1000),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.OccurredOn, name: "IX_AuditLogs_OccurredOn")
                .Index(t => new { t.UserId, t.OccurredOn }, name: "IX_AuditLogs_UserId_OccurredOn")
                .Index(t => t.RequestId, name: "IX_AuditLogs_RequestId")
                .Index(t => t.Action, name: "IX_AuditLogs_Action")
                .Index(t => new { t.EntityType, t.EntityId }, name: "IX_AuditLogs_Entity")
                .Index(t => new { t.ParentType, t.ParentId }, name: "IX_AuditLogs_Parent");
            
        }
        
        public override void Down()
        {
            DropIndex("dbo.AuditLogs", "IX_AuditLogs_Parent");
            DropIndex("dbo.AuditLogs", "IX_AuditLogs_Entity");
            DropIndex("dbo.AuditLogs", "IX_AuditLogs_Action");
            DropIndex("dbo.AuditLogs", "IX_AuditLogs_RequestId");
            DropIndex("dbo.AuditLogs", "IX_AuditLogs_UserId_OccurredOn");
            DropIndex("dbo.AuditLogs", "IX_AuditLogs_OccurredOn");
            DropTable("dbo.AuditLogs");
        }
    }
}
