using Platform.Api;
using Platform.Domain;
using Xunit;

namespace Platform.UnitTests;

public class RequestFormTests
{
    private static readonly List<FormField> Lisans = new()
    {
        new("yazilim", "Yazılım adı", "text", true),
        new("adet", "Kaç kişi", "number", true),
        new("sure", "Süre", "select", true, new[] { "1 ay", "1 yıl" }),
        new("tarih", "Bitiş", "date"),
        new("acil", "Acil mi?", "checkbox"),
        new("kisi", "Kimin için", "user"),
    };
    private static readonly Guid Ayse = Guid.NewGuid();
    private static string? Name(Guid id) => id == Ayse ? "Ayşe Demir" : null;

    [Fact]
    public void GecerliCevapOzetlenir()
    {
        var (errors, values, summary) = RequestForms.ValidateAnswers(Lisans, new Dictionary<string, string?>
        {
            ["yazilim"] = " Adobe Acrobat ", ["adet"] = "2,5", ["sure"] = "1 yıl", ["tarih"] = "2027-01-31", ["acil"] = "true", ["kisi"] = Ayse.ToString(),
        }, Name);
        Assert.Empty(errors);
        Assert.Equal("Adobe Acrobat", values["yazilim"]);
        Assert.Equal("2.5", values["adet"]);
        Assert.Contains("— Form —", summary);
        Assert.Contains("Bitiş: 31 Ocak 2027", summary);
        Assert.Contains("Kimin için: Ayşe Demir", summary);
        Assert.Contains("Acil mi?: Evet", summary);
    }

    [Fact]
    public void ZorunluAlanlarEksik()
    {
        var (errors, _, _) = RequestForms.ValidateAnswers(Lisans, new Dictionary<string, string?>(), Name);
        Assert.Equal(3, errors.Count);
    }

    [Fact]
    public void TurHatalari()
    {
        var (errors, _, _) = RequestForms.ValidateAnswers(Lisans, new Dictionary<string, string?>
        {
            ["yazilim"] = "X", ["adet"] = "iki", ["sure"] = "5 yıl", ["tarih"] = "31.01.2027", ["kisi"] = Guid.NewGuid().ToString(),
        }, Name);
        Assert.Equal(4, errors.Count);
    }

    [Fact]
    public void TanimsizAlanKaydedilmez()
    {
        var (_, values, _) = RequestForms.ValidateAnswers(Lisans, new Dictionary<string, string?>
        {
            ["yazilim"] = "X", ["adet"] = "1", ["sure"] = "1 ay", ["gizli_alan"] = "<script>",
        }, Name);
        Assert.False(values.ContainsKey("gizli_alan"));
    }

    [Fact]
    public void SemaDenetimi()
    {
        Assert.Null(RequestForms.ValidateSchema(Lisans));
        Assert.NotNull(RequestForms.ValidateSchema(new List<FormField> { new("Büyük Harf", "A", "text") }));
        Assert.NotNull(RequestForms.ValidateSchema(new List<FormField> { new("a", "A", "text"), new("a", "B", "text") }));
        Assert.NotNull(RequestForms.ValidateSchema(new List<FormField> { new("s", "Seçim", "select", Options: new[] { "tek" }) }));
        Assert.NotNull(RequestForms.ValidateSchema(new List<FormField> { new("x", "X", "dosya") }));
    }

    [Fact]
    public void AdimDenetimi()
    {
        Assert.Null(RequestForms.ValidateSteps(new List<ApprovalStepDef> { new("department_manager"), new("role", Role: Roles.Admin) }));
        Assert.NotNull(RequestForms.ValidateSteps(new List<ApprovalStepDef> { new("user") }));
        Assert.NotNull(RequestForms.ValidateSteps(new List<ApprovalStepDef> { new("role", Role: Roles.Employee) }));
        Assert.NotNull(RequestForms.ValidateSteps(new List<ApprovalStepDef> { new("herkes") }));
    }

    [Fact]
    public void JsonGidipGelir()
    {
        var json = RequestForms.ToJson(Lisans);
        Assert.Equal(Lisans.Count, RequestForms.ParseFields(json).Count);
        Assert.Contains("Yazılım adı", json);   // Türkçe karakter kaçırılmadan saklanır
        Assert.Empty(RequestForms.ParseFields("bozuk"));
    }

    [Fact]
    public void VarsayilanTurlerGecerli()
    {
        var types = RequestTypeDefaults.For(Guid.NewGuid());
        Assert.Equal(4, types.Count);
        foreach (var t in types)
        {
            Assert.Null(RequestForms.ValidateSchema(RequestForms.ParseFields(t.FormSchema)));
            Assert.Null(RequestForms.ValidateSteps(RequestForms.ParseSteps(t.ApprovalSteps)));
        }
        Assert.Equal(2, RequestForms.ParseSteps(types[2].ApprovalSteps).Count);   // lisans: yönetici + Admin
    }
}

public class ApprovalRuleTests
{
    private static Approvals.UserLite U(string name, string role, string? dep) => new(Guid.NewGuid(), name, $"{name}@x.com", role, dep);
    private static readonly Approvals.UserLite Emp = U("Ayşe", Roles.Employee, "Muhasebe");
    private static readonly Approvals.UserLite MuhasebeMgr = U("Zeynep", Roles.Manager, "Muhasebe");
    private static readonly Approvals.UserLite ItMgr = U("Ahmet", Roles.Manager, "IT Destek");
    private static readonly Approvals.UserLite Admin = U("Kerem", Roles.Admin, "Yönetim");

    [Fact]
    public void DepartmanYoneticisiBulunur()
    {
        var (id, _) = Approvals.Resolve(new ApprovalStepDef("department_manager"), Emp, new[] { Emp, ItMgr, MuhasebeMgr, Admin });
        Assert.Equal(MuhasebeMgr.Id, id);
    }

    [Fact]
    public void DepartmanYoneticisiYoksaBaskaYonetici()
    {
        var (id, _) = Approvals.Resolve(new ApprovalStepDef("department_manager"), Emp, new[] { Emp, ItMgr, Admin });
        Assert.Equal(ItMgr.Id, id);
    }

    [Fact]
    public void KendiTalebiniOnaylayamaz()
    {
        var (id, _) = Approvals.Resolve(new ApprovalStepDef("department_manager"), MuhasebeMgr, new[] { MuhasebeMgr, Admin });
        Assert.Equal(Admin.Id, id);
    }

    [Fact]
    public void RolAdimi()
    {
        var (id, role) = Approvals.Resolve(new ApprovalStepDef("role", Role: Roles.Admin), Emp, new[] { Emp, Admin });
        Assert.Null(id);
        Assert.Equal(Roles.Admin, role);
    }

    [Fact]
    public void KararYetkisi()
    {
        var a = new TicketApproval { ApproverId = MuhasebeMgr.Id, Status = ApprovalState.Pending };
        Assert.True(Approvals.CanDecide(a, MuhasebeMgr.Id, Roles.Manager, Emp.Id));
        Assert.False(Approvals.CanDecide(a, ItMgr.Id, Roles.Manager, Emp.Id));
        Assert.True(Approvals.CanDecide(a, Admin.Id, Roles.Admin, Emp.Id));          // Admin her adımda karar verebilir
        Assert.False(Approvals.CanDecide(a, Admin.Id, Roles.Admin, Admin.Id));        // ama kendi talebinde değil
        a.Status = ApprovalState.Approved;
        Assert.False(Approvals.CanDecide(a, MuhasebeMgr.Id, Roles.Manager, Emp.Id));  // karar verilmiş adım
        var r = new TicketApproval { ApproverRole = Roles.Admin, Status = ApprovalState.Pending };
        Assert.False(Approvals.CanDecide(r, ItMgr.Id, Roles.Manager, Emp.Id));
    }
}
