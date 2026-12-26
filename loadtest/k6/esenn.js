// ESENN yük testi (k6). Gerçekçi bir mesai saati karışımı:
//   çalışan: kendi talepleri, bilgi bankası araması, arada yeni talep
//   destek ekibi: açık talep kuyruğu (sayfalı + arama), talep detayı
//   yönetici: gösterge paneli, SLA raporu
// Ayarlar ortam değişkeniyle: VUS (eşzamanlı kullanıcı, varsayılan 100), SURE (sabit yük süresi, 2m),
// BASE (http://web), ETIKET (rapora yazılan ad), YAZMA (yeni talep oranı, 0.03).
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Trend, Counter } from 'k6/metrics';

const BASE = __ENV.BASE || 'http://web';
const VUS = parseInt(__ENV.VUS || '100', 10);
const SURE = __ENV.SURE || '2m';
const ETIKET = __ENV.ETIKET || 'yuk';
const YAZMA = parseFloat(__ENV.YAZMA || '0.03');
const ASISTAN = parseFloat(__ENV.ASISTAN || '0');   // asistan sorusu oranı (ör. 0.01). Ollama gerekir; süresi ayrı raporlanır
const CALISAN = parseInt(__ENV.CALISAN || '20', 10);   // kaç farklı çalışan hesabı (demo verisinde 3)
const SIFRE = __ENV.SIFRE || 'Demo123!';

export const options = {
  setupTimeout: '5m',
  scenarios: {
    mesai: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: [
        { duration: '30s', target: VUS },   // ısınma: kullanıcılar sırayla gelir
        { duration: SURE, target: VUS },    // sabit yük (ölçüm)
        { duration: '10s', target: 0 },
      ],
      gracefulRampDown: '10s',
    },
    // Test sürerken de giriş yapılabiliyor mu? Giriş IP başına dakikada 10 istekle sınırlı; dakikada 4 deneme sınırın altında kalır.
    giris: {
      executor: 'constant-arrival-rate', exec: 'girisYap', rate: 4, timeUnit: '1m', duration: SURE, startTime: '65s',
      preAllocatedVUs: 2,
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],             // %1'den az hata
    'islem{grup:uygulama}': ['p(95)<500'],      // yol haritası hedefi: asistan hariç p95 < 500 ms
    'islem{tur:kuyruk}': ['p(95)<1500'],
    // Aşağıdakiler raporda işlem bazında süre görünsün diye (k6 alt ölçümleri yalnızca eşik varsa özetler)
    'islem{tur:taleplerim}': ['p(95)<5000'],
    'islem{tur:bilgi_bankasi}': ['p(95)<5000'],
    'islem{tur:yeni_talep}': ['p(95)<10000'],
    'islem{tur:talep_detayi}': ['p(95)<5000'],
    'islem{tur:pano}': ['p(95)<5000'],
    'islem{tur:sla_raporu}': ['p(95)<5000'],
    'islem{tur:mesaj}': ['p(95)<5000'],
    'islem{tur:giris}': ['p(95)<5000'],
    'islem{tur:asistan}': ['p(95)<60000'],
  },
  summaryTrendStats: ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

const islem = new Trend('islem', true);
const yeniTalep = new Counter('yeni_talep');

function giris(email) {
  const r = http.post(`${BASE}/api/auth/login`, JSON.stringify({ email, password: SIFRE }),
    { headers: { 'Content-Type': 'application/json' }, tags: { tur: 'giris' } });
  if (r.status !== 200) throw new Error(`${email} giriş yapamadı: HTTP ${r.status} ${r.body}`);
  // AUTH_BODY_TOKEN=false iken token gövdede dönmez, httpOnly çerezden okunur
  return r.json('token') || r.cookies.esenn_at[0].value;
}

export function setup() {
  // Giriş uç noktası IP başına dakikada 10 istekle sınırlı (kaba kuvvete karşı); bu yüzden oturumlar bir kez açılır.
  const t = {
    calisan: ['ayse@anka.com', 'burak@anka.com', 'selin@anka.com'].map(giris),   // aşağıda deneme çalışanlarıyla değişir
    destek: ['ali@anka.com', 'mehmet@anka.com'].map(giris),
    yonetici: [giris('yonetici@anka.com')],
  };
  const liste = http.get(`${BASE}/api/tickets?page=1&pageSize=200`, { headers: hdr(t.destek[0]) });
  const ids = (liste.json('items') || []).map((x) => x.id);
  // Yeni talepler 3 hesapta birikmesin: gerçekte her çalışanın birkaç on talebi olur. Deneme çalışanlarından CALISAN kişi açılır.
  const kisiler = (http.get(`${BASE}/api/users`, { headers: hdr(t.yonetici[0]) }).json() || [])
    .map((u) => u.email).filter((e) => e.startsWith('deneme-') && !e.startsWith('deneme-destek-')).slice(0, CALISAN);
  if (kisiler.length) {
    t.calisan = kisiler.map((e, i) => {
      if (i % 9 === 0) sleep(61);   // giriş sınırı: dakikada 10
      return giris(e);
    });
  }
  return { t, ids };
}

function hdr(tok) {
  return { Authorization: `Bearer ${tok}`, 'Content-Type': 'application/json' };
}

function sec(arr) {
  return arr[Math.floor(Math.random() * arr.length)];
}

function olc(tur, r, beklenen = 200) {
  islem.add(r.timings.duration, { tur, grup: tur === 'asistan' ? 'yapay_zeka' : 'uygulama' });
  check(r, { [`${tur} ${beklenen}`]: (x) => x.status === beklenen });
}

// Dakikada 4 giriş (yukarıdaki "giris" senaryosu)
export function girisYap() {
  olc('giris', http.post(`${BASE}/api/auth/login`, JSON.stringify({ email: 'burak@anka.com', password: SIFRE }),
    { headers: { 'Content-Type': 'application/json' }, tags: { tur: 'giris' } }));
}

const ARAMA = ['vpn', 'yazıcı', 'şifre', 'outlook', 'teams', 'erp', 'wi-fi', 'monitör'];

export default function (d) {
  const p = Math.random();
  if (Math.random() < ASISTAN) {
    olc('asistan', http.post(`${BASE}/api/assistant/ask`, JSON.stringify({ question: `${sec(ARAMA)} sorunu yaşıyorum, ne yapmalıyım?` }),
      { headers: hdr(sec(d.t.calisan)), tags: { tur: 'asistan' }, timeout: '90s' }));
  } else if (d.ids.length && Math.random() < YAZMA / 2) {
    olc('mesaj', http.post(`${BASE}/api/tickets/${sec(d.ids)}/messages`, JSON.stringify({ body: '[Yük testi] iç not', internal: true }),
      { headers: hdr(sec(d.t.destek)), tags: { tur: 'mesaj' } }));
  } else if (p < YAZMA) {
    const r = http.post(`${BASE}/api/tickets`, JSON.stringify({
      title: `[Yük testi] ${sec(ARAMA)} sorunu ${__VU}-${__ITER}`,
      description: 'k6 yük testi tarafından oluşturuldu.', category: 'Diğer', priority: 'Low',
    }), { headers: hdr(sec(d.t.calisan)), tags: { tur: 'yeni_talep' } });
    olc('yeni_talep', r);
    if (r.status === 200) yeniTalep.add(1);
  } else if (p < 0.35) {
    olc('taleplerim', http.get(`${BASE}/api/tickets/mine`, { headers: hdr(sec(d.t.calisan)), tags: { tur: 'taleplerim' } }));
  } else if (p < 0.55) {
    olc('bilgi_bankasi', http.get(`${BASE}/api/kb/articles?q=${encodeURIComponent(sec(ARAMA))}`,
      { headers: hdr(sec(d.t.calisan)), tags: { tur: 'bilgi_bankasi' } }));
  } else if (p < 0.75) {
    const arama = Math.random() < 0.3 ? `&search=${encodeURIComponent(sec(ARAMA))}` : '';
    olc('kuyruk', http.get(`${BASE}/api/tickets?page=1&pageSize=25&open=true${arama}`,
      { headers: hdr(sec(d.t.destek)), tags: { tur: 'kuyruk' } }));
  } else if (p < 0.88 && d.ids.length) {
    olc('talep_detayi', http.get(`${BASE}/api/tickets/${sec(d.ids)}`, { headers: hdr(sec(d.t.destek)), tags: { tur: 'talep_detayi' } }));
  } else if (p < 0.96) {
    olc('pano', http.get(`${BASE}/api/dashboard/summary`, { headers: hdr(d.t.yonetici[0]), tags: { tur: 'pano' } }));
  } else {
    olc('sla_raporu', http.get(`${BASE}/api/reports/sla`, { headers: hdr(d.t.yonetici[0]), tags: { tur: 'sla_raporu' } }));
  }
  sleep(0.5 + Math.random());   // kullanıcı düşünme süresi
}

export function handleSummary(data) {
  return {
    [`/lt/sonuc/${ETIKET}.json`]: JSON.stringify(data),
    stdout: `\n${ETIKET}: p95=${data.metrics['islem{grup:uygulama}'].values['p(95)'].toFixed(0)} ms (asistan hariç), ` +
      `hata=%${(data.metrics.http_req_failed.values.rate * 100).toFixed(2)}, ` +
      `istek/sn=${data.metrics.http_reqs.values.rate.toFixed(1)}\n`,
  };
}
