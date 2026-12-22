using System.Net;
using System.Net.Sockets;
using System.Text;
using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class MimeTests
{
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s.Replace("\n", "\r\n"));

    [Fact]
    public void OutlookTarziTurkceVeEk()
    {
        var raw = B("""
            From: =?iso-8859-9?q?=C7a=F0r=FD_=D6zt=FCrk?= <cagri@anka.com>
            Subject: =?iso-8859-9?q?VPN_ba=F0lant=FDs=FD_koptu?=
            Authentication-Results: mx.google.com; dkim=pass header.i=@anka.com;
             spf=pass smtp.mailfrom=cagri@anka.com; dmarc=pass header.from=anka.com
            Content-Type: multipart/mixed; boundary="SINIR"

            --SINIR
            Content-Type: text/plain; charset="iso-8859-9"
            Content-Transfer-Encoding: quoted-printable

            Evden ba=F0lanam=FDyorum, hata 809.=
             Te=FEekk=FCrler.
            --SINIR
            Content-Type: application/pdf; name="rapor.pdf"
            Content-Disposition: attachment; filename="rapor.pdf"
            Content-Transfer-Encoding: base64

            JVBERi0xLjQgdGVzdA==
            --SINIR--
            """);
        var m = Mime.Parse(raw);
        Assert.Equal("Çağrı Öztürk <cagri@anka.com>", m.From);
        Assert.Equal("VPN bağlantısı koptu", m.Subject);
        Assert.Equal("Evden bağlanamıyorum, hata 809. Teşekkürler.", m.Text);
        Assert.Equal(Mime.AuthVerdict.Pass, Mime.Verdict(m.AuthResults));
        var a = Assert.Single(m.Attachments);
        Assert.Equal("rapor.pdf", a.FileName);
        Assert.Equal("%PDF-1.4 test", Encoding.ASCII.GetString(a.Data));
    }

    [Fact]
    public void SadeceHtml()
    {
        var m = Mime.Parse(B("""
            From: ceo@anka.com
            Subject: =?UTF-8?B?xZ5pZnJl?= =?UTF-8?B?IHPEsWbEsXJsYW1h?=
            Content-Type: text/html; charset=utf-8

            <html><head><style>p{}</style></head><body><div>Şifremi unuttum</div><br>teşekkürler &amp; selam</body></html>
            """));
        Assert.Equal("Şifre sıfırlama", m.Subject);
        Assert.Equal("Şifremi unuttum\n\nteşekkürler & selam", m.Text);
    }

    [Fact]
    public void EkAdindaYolOlamaz() => Assert.Equal("passwd", Mime.SafeName("../../etc/passwd"));

    [Theory]
    [InlineData("mx; spf=pass smtp.mailfrom=a@b.com; dkim=none; dmarc=none", Mime.AuthVerdict.Pass)]
    [InlineData("mx; spf=fail; dkim=none; dmarc=fail", Mime.AuthVerdict.Fail)]
    [InlineData("mx; spf=softfail; dkim=fail", Mime.AuthVerdict.Fail)]
    [InlineData("mx; spf=pass; dmarc=fail", Mime.AuthVerdict.Fail)]   // DMARC kararı önce gelir
    [InlineData("mx; spf=none", Mime.AuthVerdict.None)]
    [InlineData(null, Mime.AuthVerdict.None)]
    public void GonderenDogrulama(string? header, Mime.AuthVerdict expected) => Assert.Equal(expected, Mime.Verdict(header));

    [Fact] public void TirnakKacirma() => Assert.Equal("\"a\\\"b\\\\c\"", ImapClient.Quote("a\"b\\c"));
}

public class ImapTests
{
    // Yerel sahte IMAP sunucusu: komutları kaydeder, hazır cevaplar verir
    private static async Task<List<string>> Serve(TcpListener l, byte[] mail)
    {
        var seen = new List<string>();
        using var client = await l.AcceptTcpClientAsync();
        var s = client.GetStream();
        var r = new StreamReader(s, Encoding.UTF8);
        async Task W(string x) { var b = Encoding.ASCII.GetBytes(x); await s.WriteAsync(b); }
        await W("* OK IMAP4rev1 hazır\r\n");
        while (await r.ReadLineAsync() is string line)
        {
            var tag = line.Split(' ')[0];
            var cmd = line[(tag.Length + 1)..];
            seen.Add(cmd);
            if (cmd.StartsWith("LOGIN")) await W($"{tag} OK giriş\r\n");
            else if (cmd == "AUTHENTICATE PLAIN")
            {
                await W("+ \r\n");
                seen.Add("PLAIN " + Encoding.UTF8.GetString(Convert.FromBase64String((await r.ReadLineAsync())!)).Replace('\0', '|'));
                await W($"{tag} OK giriş\r\n");
            }
            else if (cmd.StartsWith("SELECT")) await W($"* 2 EXISTS\r\n{tag} OK [READ-WRITE] seçildi\r\n");
            else if (cmd == "UID SEARCH UNSEEN") await W($"* SEARCH 7 9\r\n{tag} OK\r\n");
            else if (cmd.StartsWith("UID FETCH 7 (RFC822.SIZE)")) await W($"* 1 FETCH (UID 7 RFC822.SIZE {mail.Length})\r\n{tag} OK\r\n");
            else if (cmd.StartsWith("UID FETCH 7 (BODY.PEEK[])"))
            {
                await W($"* 1 FETCH (UID 7 BODY[] {{{mail.Length}}}\r\n");
                await s.WriteAsync(mail);
                await W($")\r\n{tag} OK\r\n");
            }
            else if (cmd.StartsWith("UID STORE")) await W($"{tag} OK\r\n");
            else if (cmd == "LOGOUT") { await W($"* BYE\r\n{tag} OK\r\n"); break; }
            else await W($"{tag} BAD bilinmiyor\r\n");
        }
        return seen;
    }

    [Fact]
    public async Task OkunmamisEpostaCekilir()
    {
        var mail = Encoding.UTF8.GetBytes("From: a@anka.com\r\nSubject: Test\r\n\r\nGövde {literal} satırı\r\n");
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        var server = Serve(l, mail);
        await using (var c = new ImapClient())
        {
            await c.ConnectAsync("127.0.0.1", port, "none", default);
            await c.LoginAsync("destek@anka.com", "gizli\"sifre", default);
            await c.SelectAsync("INBOX", default);
            Assert.Equal(new List<long> { 7, 9 }, await c.SearchUnseenAsync(default));
            Assert.Equal(mail.Length, await c.SizeAsync(7, default));
            var raw = await c.FetchAsync(7, default);
            Assert.True(mail.SequenceEqual(raw!));
            await c.MarkSeenAsync(7, default);
            await c.LogoutAsync(default);
        }
        var cmds = await server;
        l.Stop();
        Assert.Contains("LOGIN \"destek@anka.com\" \"gizli\\\"sifre\"", cmds);
        Assert.Contains("UID STORE 7 +FLAGS.SILENT (\\Seen)", cmds);
        Assert.Equal("Test", Mime.Parse(mail).Subject);
    }

    [Fact]
    public async Task TurkceSifreAuthenticatePlain()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var server = Serve(l, Array.Empty<byte>());
        await using (var c = new ImapClient())
        {
            await c.ConnectAsync("127.0.0.1", ((IPEndPoint)l.LocalEndpoint).Port, "none", default);
            await c.LoginAsync("destek@anka.com", "Şifre2026ğ", default);
            await c.LogoutAsync(default);
        }
        var cmds = await server;
        l.Stop();
        Assert.Contains("PLAIN |destek@anka.com|Şifre2026ğ", cmds);
    }
}
