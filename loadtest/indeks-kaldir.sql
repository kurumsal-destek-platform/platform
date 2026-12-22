-- Karşılaştırma için: talep tablosuna eklenen performans indekslerini geçici olarak kaldırır
DROP INDEX IF EXISTS "IX_Tickets_TenantId_CreatedAt";
DROP INDEX IF EXISTS "IX_Tickets_TenantId_Status";
DROP INDEX IF EXISTS "IX_Tickets_AssigneeId";
DROP INDEX IF EXISTS "IX_Tickets_ReporterId";
ANALYZE "Tickets";
