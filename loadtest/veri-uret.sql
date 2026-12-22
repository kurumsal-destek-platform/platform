-- Yük testi verisi: Anka Lojistik'i ~1.500 çalışanlı, 2 yıllık geçmişi olan bir firmaya büyütür (~100.000 talep).
--  * 1.500 deneme çalışanı (şifre demo ile aynı) talepleri açar; destek ekibi mevcut 2 kişi + 8 deneme personeli
--  * Talepler son 2 yıla dağılır; 10 günden eski olanların hepsi çözülmüş/kapanmış, son 10 günün yarısı açık
--    (gerçek bir destek masasında açık talep sayısı yüzlerle sınırlıdır)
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
  calisan uuid[];
  destek uuid[];
  mevcut int;
BEGIN
  -- Deneme çalışanları ve destek personeli (mevcut bir hesabın kopyası; e-posta ve ad farklı)
  CREATE TEMP TABLE yeni_kisi AS
    SELECT u.* FROM "Users" u CROSS JOIN generate_series(1, 1500) WHERE u."Email" = 'ayse@anka.com';
  UPDATE yeni_kisi SET "Id" = gen_random_uuid(), "FullName" = 'Deneme Çalışanı',
    "Email" = 'deneme-' || substr(md5(random()::text || clock_timestamp()::text), 1, 12) || '@anka.com';
  INSERT INTO "Users" SELECT * FROM yeni_kisi;
  CREATE TEMP TABLE yeni_destek AS
    SELECT u.* FROM "Users" u CROSS JOIN generate_series(1, 8) WHERE u."Email" = 'ali@anka.com';
  UPDATE yeni_destek SET "Id" = gen_random_uuid(), "FullName" = 'Deneme Destek',
    "Email" = 'deneme-destek-' || substr(md5(random()::text || clock_timestamp()::text), 1, 10) || '@anka.com';
  INSERT INTO "Users" SELECT * FROM yeni_destek;
  calisan := ARRAY(SELECT "Id" FROM yeni_kisi);
  destek := ARRAY(SELECT "Id" FROM yeni_destek) || ARRAY(SELECT "Id" FROM "Users" WHERE "Email" IN ('ali@anka.com', 'mehmet@anka.com'));

  CREATE TEMP TABLE kaynak AS SELECT * FROM "Tickets" WHERE "TenantId" = tid AND "MergedIntoId" IS NULL;
  SELECT count(*) INTO mevcut FROM "Tickets" WHERE "TenantId" = tid;
  WHILE mevcut < hedef LOOP
    CREATE TEMP TABLE kopya AS SELECT k.* FROM kaynak k CROSS JOIN generate_series(1, 20);
    UPDATE kopya SET
      "Id" = gen_random_uuid(),
      "CreatedAt" = now() - (random() * interval '730 days'),
      "ReporterId" = calisan[1 + floor(random() * array_length(calisan, 1))::int],
      "AssigneeId" = destek[1 + floor(random() * array_length(destek, 1))::int],
      "Watchers" = '{}', "ProblemId" = NULL, "IncidentId" = NULL, "WorkItemId" = NULL, "MergedIntoId" = NULL,
      "ApprovalStatus" = NULL, "RequestTypeId" = NULL;
    UPDATE kopya SET
      "Status" = CASE WHEN "CreatedAt" < now() - interval '10 days' THEN (CASE WHEN random() < 0.8 THEN 'closed' ELSE 'resolved' END)
                      WHEN random() < 0.5 THEN 'resolved'
                      ELSE (ARRAY['open', 'assigned', 'in_progress', 'waiting'])[1 + floor(random() * 4)::int] END;
    UPDATE kopya SET "ResolvedAt" = CASE WHEN "Status" IN ('closed', 'resolved') THEN "CreatedAt" + (random() * interval '72 hours') END,
                     "AssigneeId" = CASE WHEN "Status" = 'open' THEN NULL ELSE "AssigneeId" END;
    INSERT INTO "Tickets" SELECT * FROM kopya;
    DROP TABLE kopya;
    SELECT count(*) INTO mevcut FROM "Tickets" WHERE "TenantId" = tid;
  END LOOP;
  RAISE NOTICE 'Anka Lojistik: % talep, % çalışan, % açık talep', mevcut,
    (SELECT count(*) FROM "Users" WHERE "TenantId" = tid),
    (SELECT count(*) FROM "Tickets" WHERE "TenantId" = tid AND "Status" NOT IN ('closed', 'resolved'));
END $$;
ANALYZE "Tickets";
ANALYZE "Users";
