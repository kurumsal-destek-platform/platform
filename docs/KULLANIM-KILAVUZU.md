# ESENN kullanım kılavuzu

Ekran görüntüleri demo verisiyle alınmıştır. Her ekran açık ve koyu görünümde, bilgisayarda ve telefonda çalışır.

## Herkes için

### Giriş ve iki adımlı doğrulama

![Giriş ekranı](kilavuz/giris.png)

1. E-posta ve şifrenizi yazın. Şirketiniz kurumsal girişi açtıysa **Microsoft ile giriş yap** düğmesi görünür.
2. İki adımlı doğrulamayı açmak için **Profil > Güvenlik > İki adımlı doğrulamayı aç** deyin, QR kodu telefonunuzdaki doğrulama uygulamasıyla okutun ve 6 haneli kodu yazın.
3. Size verilen 10 kurtarma kodunu indirin ya da kopyalayın. Telefonunuza ulaşamazsanız giriş ekranında **Kurtarma kodu kullan** deyin. Her kod bir kez çalışır.

Aynı sayfada açık oturumlarınızı görür, tanımadığınız cihazı kapatırsınız.

### Yeni talep

![Çalışanın ana sayfası](kilavuz/calisan-ana.png)

1. **Yeni talep** deyin ya da klavyede `C` tuşuna basın.
2. Türü seçin. Form yalnızca o konuda gereken bilgileri sorar.
3. Hata ekranınız varsa `Ctrl+V` ile yapıştırın; hata mesajını sistem okur.
4. Sağda benzer çözümler çıkar. İşinizi görürse talep açmadan bitirebilirsiniz.

![Yazılım lisansı formu](kilavuz/yeni-talep.png)

### Talebi izlemek

Üstteki noktalı iz talebin nerede olduğunu gösterir. Onay isteyen taleplerde kararın kimde beklediği ve varsa ret gerekçesi görünür.

![Talep ayrıntısı](kilavuz/talep-detay.png)

### Arama

`Ctrl+K` (Mac'te `⌘K`) talep, makale, iş ve sayfaları arar. Yazıya `?` ile başlarsanız cümleniz filtreye dönüşür.

## Onay verenler

![Telefonda onay](kilavuz/onay-telefon.png)

**Onaylarım** sayfasında bekleyenler toplanır, menüde sayısı görünür. **Onayla** tek dokunuştur; **Reddet** gerekçe ister. E-postadaki düğmeler de aynı kararı açar.

## Destek ekibi ve yöneticiler

### Talepler

![Talep listesi](kilavuz/talepler.png)

SLA süresi aşılanları ya da dolmak üzere olanları tek tıkla süzün. Uzmanı ve durumu listeden değiştirebilirsiniz.

### Tekrarlayan sorunlar

![Tekrarlayan sorunlar](kilavuz/tekrarlayan.png)

1. Aynı sorunu anlatan talepler kendiliğinden gruplanır.
2. **Problem kaydı oluştur** talepleri tek kayda bağlar; **Projeye görev aç** ayrıca bir projeye iş ekler.
3. Kayıtta kök nedeni ve geçici çözümü yazın. Geçici çözümü kaydettiğinizde açık taleplerin sahiplerine duyurulur; isterseniz bilgi bankasında yayınlarsınız.
4. Kalıcı çözümü yazıp **Problemi çöz** deyin; bağlı açık talepler de birlikte çözülebilir.

### Cümleyle arama

![Cümleyle arama](kilavuz/cumleyle-arama.png)

Örnek: “geçen ay muhasebede SLA'yı aşan talepler”. Sistem ne anladığını etiketlerle gösterir. Etikete tıklayıp değeri değiştirin, çarpıyla kaldırın ya da **Koşul ekle** deyin. Çalışanlar yalnızca kendi taleplerini görür.

### Raporlar

![Raporlar](kilavuz/raporlar.png)

Dönem, departman ve kategori seçin. Grafiğin üzerindeki **Tablo** bağlantısı sayıları gösterir. **Excel olarak indir** ekrandaki süzgeçlerle bütün satırları verir. Sayfanın adresi süzgeçleri içerir; kopyalayıp paylaşabilirsiniz.

### Talep türü oluşturmak

![Talep türü düzenleyici](kilavuz/tur-duzenleyici.png)

**Yönetim > Talep türleri > Yeni tür**: ad ve simge verin, alan ekleyin, sürükleyerek ya da oklarla sıralayın, onay adımlarını seçin. Sağda çalışanın göreceği form canlı görünür.

## Admin

### Kimlik ve güvenlik

![Kimlik ayarları](kilavuz/kimlik.png)

- **Tüm kullanıcılar için zorunlu**: iki adımlı doğrulamayı herkese şart koşar. Önce kendi hesabınızda açmanız gerekir.
- **Kurumsal giriş**: Entra uygulama bilgilerini yazıp kaydedin, **Bağlantıyı test et** deyin, sonra açın. Entra tarafındaki adımlar: [KURUMSAL-GIRIS.md](KURUMSAL-GIRIS.md).
- Telefonunu kaybeden kullanıcı için: **Kullanıcılar > satırdaki menü > İki adımlı doğrulamayı sıfırla**.

### Sistem ve denetim

![Sistem durumu](kilavuz/sistem.png)

Bileşenlerin durumunu görür, şirket verisinin yalıtımını sınar, denetim kaydının sonradan değiştirilmediğini doğrularsınız. Saklama süreleri **Ayarlar > Veri ve gizlilik** altındadır.

## Bir şey ters giderse

Hata mesajının altında bir **Destek numarası** varsa kopyalayıp BT ekibine iletin; sunucu kaydında o numarayla bulunur.

## Klavye

| Tuş | İş |
| --- | --- |
| `Ctrl+K` / `⌘K` | Ara |
| `?` | Cümleyle soru sor |
| `C` | Yeni talep |
| `Esc` | Açık pencereyi kapat |
