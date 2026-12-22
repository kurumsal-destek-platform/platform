-- indeks-kaldir.sql'in tersi (migration'daki tanımların aynısı)
CREATE INDEX IF NOT EXISTS "IX_Tickets_TenantId_CreatedAt" ON "Tickets" ("TenantId", "CreatedAt");
CREATE INDEX IF NOT EXISTS "IX_Tickets_TenantId_Status" ON "Tickets" ("TenantId", "Status");
CREATE INDEX IF NOT EXISTS "IX_Tickets_AssigneeId" ON "Tickets" ("AssigneeId");
CREATE INDEX IF NOT EXISTS "IX_Tickets_ReporterId" ON "Tickets" ("ReporterId");
ANALYZE "Tickets";
