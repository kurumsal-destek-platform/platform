-- Yük testi verisi: Anka Lojistik'in mevcut taleplerini çoğaltarak ~100.000 talebe çıkarır.
-- Tarihler son 2 yıla dağıtılır, durumların çoğu kapalıdır (gerçek bir firmadaki gibi).
-- Çalıştırma: docker compose exec -T db psql -U platform -d platform -v hedef=100000 < loadtest/veri-uret.sql
\set ON_ERROR_STOP on
\if :{?hedef}
\else
  \set hedef 100000
\endif
SELECT set_config('lt.hedef', :'hedef', false);
DO $$
DECLARE
  tid uuid := (SELECT "Id" FROM "Tenants" WHERE "Name" = 'Anka Lojistik' LIMIT 1);
  hedef int := current_setting('lt.hedef')::int;
  mevcut int;
  tur int := 0;
BEGIN
  CREATE TEMP TABLE kaynak AS SELECT * FROM "Tickets" WHERE "TenantId" = tid AND "MergedIntoId" IS NULL;
  SELECT count(*) INTO mevcut FROM "Tickets" WHERE "TenantId" = tid;
  WHILE mevcut < hedef LOOP
    tur := tur + 1;
    CREATE TEMP TABLE kopya AS SELECT * FROM kaynak;
    UPDATE kopya SET
      "Id" = gen_random_uuid(),
      "CreatedAt" = now() - (random() * interval '730 days'),
      "Status" = CASE WHEN random() < 0.85 THEN 'closed' WHEN random() < 0.5 THEN 'resolved' ELSE "Status" END,
      "Watchers" = '{}', "ProblemId" = NULL, "IncidentId" = NULL, "WorkItemId" = NULL;
    UPDATE kopya SET "ResolvedAt" = "CreatedAt" + (random() * interval '72 hours')
      WHERE "Status" IN ('closed', 'resolved');
    INSERT INTO "Tickets" SELECT * FROM kopya;
    DROP TABLE kopya;
    SELECT count(*) INTO mevcut FROM "Tickets" WHERE "TenantId" = tid;
  END LOOP;
  RAISE NOTICE 'Anka Lojistik talep sayısı: %', mevcut;
END $$;
ANALYZE "Tickets";
