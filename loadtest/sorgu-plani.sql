-- Talep kuyruğu sorgusunun planı: indeksle ve indekssiz (EXPLAIN ANALYZE gerçek süreyi ölçer)
\pset pager off
\echo '=== İndeksli: açık talep kuyruğu (TenantId + Status) ==='
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF)
SELECT "Id" FROM "Tickets" WHERE "TenantId" = (SELECT "Id" FROM "Tenants" WHERE "Name" = 'Anka Lojistik')
  AND "Status" IN ('open', 'assigned', 'in_progress') ORDER BY "CreatedAt" DESC LIMIT 25;
\echo '=== İndeksli: kişinin talepleri (ReporterId) ==='
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF)
SELECT "Id" FROM "Tickets" WHERE "ReporterId" = (SELECT "Id" FROM "Users" WHERE "Email" = 'ayse@anka.com') ORDER BY "CreatedAt" DESC;
BEGIN;
DROP INDEX "IX_Tickets_TenantId_Status"; DROP INDEX "IX_Tickets_TenantId_CreatedAt"; DROP INDEX "IX_Tickets_ReporterId";
\echo '=== İndekssiz: açık talep kuyruğu ==='
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF)
SELECT "Id" FROM "Tickets" WHERE "TenantId" = (SELECT "Id" FROM "Tenants" WHERE "Name" = 'Anka Lojistik')
  AND "Status" IN ('open', 'assigned', 'in_progress') ORDER BY "CreatedAt" DESC LIMIT 25;
\echo '=== İndekssiz: kişinin talepleri ==='
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF)
SELECT "Id" FROM "Tickets" WHERE "ReporterId" = (SELECT "Id" FROM "Users" WHERE "Email" = 'ayse@anka.com') ORDER BY "CreatedAt" DESC;
ROLLBACK;
