#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CMS.Base;
using CMS.DataEngine;
using CMS.DocumentEngine;
using CMS.Membership;
using CMS.SiteProvider;
using CMS.Synchronization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace YkbYapikredi.Web.Controllers
{
    // Temporary Kentico 13 ASP.NET Core maintenance tool. Copy to the REAL web app.
    // GET previews; POST updates the reviewed snapshot. Neither action synchronizes targets.
    [Route("local-tools/button-label-case")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class ButtonLabelCaseController : Controller
    {
        private const string PageTypeClassName = "YkbYapikredi.ButtonComponent";
        // Empty uses the site resolved by Kentico for this local request.
        private const string TargetSiteName = "";
        private const int PlanLifetimeMinutes = 30;
        private static readonly string[] Cultures = { "tr-TR", "en-US" };
        private static readonly object UpdateLock = new object();
        private readonly IWebHostEnvironment environment;
        private readonly IAntiforgery antiforgery;
        private readonly IDataProtector protector;
        private readonly ILogger<ButtonLabelCaseController> logger;

        public ButtonLabelCaseController(IWebHostEnvironment environment, IAntiforgery antiforgery,
            IDataProtectionProvider protection, ILogger<ButtonLabelCaseController> logger)
        {
            this.environment = environment;
            this.antiforgery = antiforgery;
            this.logger = logger;
            protector = protection.CreateProtector("YkbYapikredi.ButtonLabelCase.Plan.v1");
        }

        [HttpGet]
        public IActionResult Index()
        {
            if (!IsLocalDevelopment()) return NotFound();
            try
            {
                var plan = BuildPlan();
                var seal = new PreviewSeal
                {
                    SiteId = plan.Report.SiteId,
                    Fingerprint = Fingerprint(plan),
                    ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(PlanLifetimeMinutes)
                };
                var token = protector.Protect(JsonSerializer.Serialize(seal));
                return Render(plan.Report, token);
            }
            catch (Exception error)
            {
                logger.LogError(error, "Buton etiketi önizlemesi oluşturulamadı.");
                var report = new UpdateReport();
                report.Errors.Add(error.Message);
                return Render(report, null, 500);
            }
        }

        [HttpPost("apply")]
        [ValidateAntiForgeryToken]
        public IActionResult Apply([FromForm] string planToken)
        {
            if (!IsLocalDevelopment()) return NotFound();
            if (!ModelState.IsValid) return BadRequest("Geçersiz istek.");
            PreviewSeal seal;
            try
            {
                seal = JsonSerializer.Deserialize<PreviewSeal>(protector.Unprotect(planToken ?? ""));
                if (seal == null || seal.ExpiresAtUtc < DateTimeOffset.UtcNow ||
                    seal.ExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(PlanLifetimeMinutes + 1))
                    throw new InvalidOperationException("Önizlemenin süresi dolmuş.");
            }
            catch (Exception error) when (error is CryptographicException || error is JsonException ||
                error is InvalidOperationException || error is ArgumentException)
            {
                var invalid = new UpdateReport();
                invalid.Errors.Add("Geçerli önizleme gerekli. Önizleme sayfasını yeniden açın.");
                return Render(invalid, null, 400);
            }

            lock (UpdateLock)
            {
                UpdateReport report = null;
                try
                {
                    // Synchronous Kentico writes keep content and staging records in this transaction.
                    using (new CMSActionContext { LogSynchronization = true, AllowAsyncActions = false })
                    using (var transaction = new CMSTransactionScope())
                    {
                        var plan = BuildPlan();
                        report = plan.Report;
                        if (report.Errors.Count > 0 || report.Changes.Any(row => row.Blocker != null))
                            return Render(report, null, 409);
                        if (seal.SiteId != report.SiteId || seal.Fingerprint != Fingerprint(plan))
                        {
                            report.Errors.Add("İçerik önizlemeden sonra değişmiş. Güncel listeyi yeniden önizleyin; hiçbir kayıt güncellenmedi.");
                            return Render(report, null, 409);
                        }

                        foreach (var change in plan.Changes)
                        {
                            var row = change.Row;
                            var page = GetLatest(plan.Report.SiteName, row.Culture, row.DocumentId);
                            if (page == null) throw new InvalidOperationException("Belge bulunamadı: " + row.DocumentId);
                            page.TreeProvider = plan.Tree;
                            if (page.DocumentModifiedWhen != change.Page.DocumentModifiedWhen ||
                                !string.Equals(Label(page), row.Before, StringComparison.Ordinal) || Blocker(page) != null)
                                throw new InvalidOperationException("İşlem sırasında belge değişti: " + row.DocumentId);

                            var lastTask = Tasks(row.DocumentId, report.SiteId).OrderByDescending("TaskID").TopN(1).FirstOrDefault();
                            change.PreviousTaskId = lastTask == null ? 0 : lastTask.TaskID;
                            var workflow = page.GetWorkflow();
                            // Checkout also preserves version history when content locking is off.
                            if (workflow != null) page.CheckOut();
                            page.SetValue("Label", row.After);
                            // All coupled fields were retrieved; only Label is explicitly changed.
                            DocumentHelper.UpdateDocument(page, plan.Tree, "Label");
                            if (workflow != null) page.CheckIn(null, "Buton etiketinin baş harfleri düzenlendi.");
                            if (workflow != null) page.Publish("Buton etiketinin baş harfleri düzenlendi.");
                            VerifyPersisted(change, report);
                        }
                        // Later saves may consolidate tasks. Report only tasks still present at commit.
                        foreach (var change in plan.Changes) VerifyPersisted(change, report);
                        transaction.Commit();
                    }
                    report.Applied = true;
                    report.Updated = report.Changes.Count;
                    return Render(report, null);
                }
                catch (Exception error)
                {
                    logger.LogError(error, "Buton etiketi işlemi geri alındı.");
                    report = report ?? new UpdateReport();
                    report.Applied = false;
                    report.Updated = 0;
                    report.RolledBack = true;
                    report.Errors.Add("İşlem geri alındı; bu çalıştırmadaki Label ve staging değişiklikleri kaydedilmedi. " + error.Message);
                    foreach (var row in report.Changes) { row.Actual = null; row.TaskIds = Array.Empty<int>(); }
                    return Render(report, null, 500);
                }
            }
        }

        private Plan BuildPlan()
        {
            var plan = new Plan();
            var siteName = string.IsNullOrWhiteSpace(TargetSiteName) ? SiteContext.CurrentSiteName : TargetSiteName;
            var site = string.IsNullOrWhiteSpace(siteName) ? null : SiteInfo.Provider.Get(siteName);
            if (site == null)
            {
                plan.Report.Errors.Add("Kentico sitesi çözümlenemedi. Controller içindeki TargetSiteName değerine sitenin code name'ini yazın.");
                return plan;
            }
            plan.Report.SiteId = site.SiteID;
            plan.Report.SiteName = site.SiteName;
            var administrator = UserInfoProvider.AdministratorUser;
            if (administrator == null) throw new InvalidOperationException("Kentico yönetici hesabı bulunamadı.");
            plan.Report.ExecutingUser = administrator.UserName;
            plan.Tree = new TreeProvider(administrator) { LogSynchronization = true, AllowAsyncActions = false };
            if (!DocumentSynchronizationHelper.LogContentChanges(site.SiteName))
                plan.Report.Errors.Add("Bu sitede Staging > Log content changes kapalı. Önce bu ayarı açın.");
            plan.Report.TargetServers = ServerInfo.Provider.Get().WhereEquals("ServerSiteID", site.SiteID)
                .WhereEquals("ServerEnabled", true).ToArray().Select(server => server.ServerDisplayName).ToArray();
            if (plan.Report.TargetServers.Length == 0)
                plan.Report.Errors.Add("Bu siteye bağlı etkin staging hedef sunucusu bulunamadı.");

            var seen = new HashSet<int>();
            foreach (var culture in Cultures)
            {
                foreach (var page in Published(site.SiteName, culture).OrderBy("DocumentID").ToArray())
                {
                    // No Distinct(Label): every actual document/culture is updated individually.
                    if (!seen.Add(page.DocumentID)) continue;
                    plan.Report.Total++;
                    if (!ButtonLabelCase.TryConvert(Label(page), culture, out var converted)) continue;
                    var latest = GetLatest(site.SiteName, culture, page.DocumentID);
                    var row = new ChangedRow
                    {
                        DocumentId = page.DocumentID, NodeId = page.NodeID, Culture = page.DocumentCulture,
                        Path = page.NodeAliasPath, Before = Label(page), After = converted
                    };
                    plan.Report.Changes.Add(row);
                    if (latest == null) row.Blocker = "Son sürüm bulunamadı.";
                    else
                    {
                        latest.TreeProvider = plan.Tree;
                        row.Blocker = Blocker(latest);
                        if (!string.Equals(latest.DocumentCulture, culture, StringComparison.OrdinalIgnoreCase))
                            row.Blocker = "Belgenin kültürü istenen kültürle eşleşmiyor.";
                        if (!string.Equals(Label(latest), row.Before, StringComparison.Ordinal))
                            row.Blocker = "Yayındaki etiket ile son sürüm farklı; mevcut taslağı önce çözümleyin.";
                    }
                    plan.Changes.Add(new PlannedChange { Page = latest, Row = row });
                }
            }
            if (plan.Report.Changes.Any(row => row.Blocker != null))
                plan.Report.Errors.Add("Engelli belgeler var. Taslak/checkout/linked page durumlarını çözümleyip listeyi yenileyin; toplu işlem kısmen uygulanmaz.");
            return plan;
        }

        private static MultiDocumentQuery BaseQuery(string site, string culture)
        {
            return new MultiDocumentQuery().Types(PageTypeClassName).WithCoupledColumns()
                .OnSite(site).Culture(culture).CombineWithDefaultCulture(false).CombineWithAnyCulture(false);
        }

        private static MultiDocumentQuery Published(string site, string culture) =>
            BaseQuery(site, culture).Published().PublishedVersion();

        private static TreeNode GetLatest(string site, string culture, int documentId) =>
            BaseQuery(site, culture).LatestVersion().WhereEquals("DocumentID", documentId).TopN(1).FirstOrDefault();

        private static ObjectQuery<StagingTaskInfo> Tasks(int documentId, int siteId) =>
            StagingTaskInfo.Provider.Get().WhereEquals("TaskDocumentID", documentId).WhereEquals("TaskSiteID", siteId);

        private static void VerifyPersisted(PlannedChange change, UpdateReport report)
        {
            var row = change.Row;
            var persisted = Published(report.SiteName, row.Culture)
                .WhereEquals("DocumentID", row.DocumentId).TopN(1).FirstOrDefault();
            if (persisted == null || !string.Equals(Label(persisted), row.After, StringComparison.Ordinal))
                throw new InvalidOperationException("Yayınlanan Label doğrulanamadı: " + row.DocumentId);
            row.Actual = Label(persisted);
            row.TaskIds = Tasks(row.DocumentId, report.SiteId)
                .WhereGreaterThan("TaskID", change.PreviousTaskId).ToArray().Select(task => task.TaskID).ToArray();
            if (row.TaskIds.Length == 0)
                throw new InvalidOperationException("Belge için yeni staging görevi oluşmadı: " + row.DocumentId +
                    ". Log content changes, etkin hedef sunucular ve özel staging event handler'larını kontrol edin.");
        }

        private static string Label(TreeNode page) => page.GetStringValue("Label", string.Empty);

        private static string Blocker(TreeNode page)
        {
            if (page.IsLink) return "Linked page: etiketi kaynak belgede düzenleyin.";
            if (page.IsCheckedOut) return "Belge bir kullanıcı tarafından checkout edilmiş.";
            if (page.GetWorkflow() != null && !page.IsInPublishStep)
                return "Son sürüm yayın adımında değil; mevcut taslağı önce çözümleyin.";
            return null;
        }

        private static string Fingerprint(Plan plan)
        {
            var snapshot = plan.Changes.OrderBy(change => change.Row.DocumentId).Select(change => new
            {
                change.Row.DocumentId, change.Row.Culture, change.Row.Before, change.Row.After,
                Modified = change.Page == null ? 0 : change.Page.DocumentModifiedWhen.Ticks,
                WorkflowStep = change.Page == null ? 0 : change.Page.DocumentWorkflowStepID
            });
            using (var hash = SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(snapshot))));
        }

        private IActionResult Render(UpdateReport report, string planToken, int statusCode = 200)
        {
            var html = new StringBuilder("<!doctype html><html lang=\"tr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Buton etiketlerini düzenle</title>");
            html.Append("<style>body{font:15px/1.5 Arial,sans-serif;margin:24px;color:#18283d}h1{font-size:26px}table{border-collapse:collapse;width:100%;font-size:13px}th,td{padding:10px;border:1px solid #d8e0ed;text-align:left;vertical-align:top}th{background:#eef6fb}td.label{white-space:pre-wrap;min-width:180px}tbody tr:nth-child(even){background:#f7f9fb}.scroll{overflow:auto;margin:20px 0}.error{background:#fff0ed;padding:12px}.ok{background:#e8f6ec;padding:12px}button{padding:12px 18px;background:#004990;color:white;border:0;border-radius:5px;cursor:pointer}code{overflow-wrap:anywhere}a{color:#004990}</style></head><body>");
            html.Append("<h1>Buton etiketlerini düzenle</h1><p>Site: <strong>").Append(E(report.SiteName))
                .Append("</strong> · Kültürler: tr-TR, en-US · Alan: <code>Label</code></p>");
            html.Append("<p>Yayınlanan belge: ").Append(report.Total).Append(" · Değişiklik: ").Append(report.Changes.Count)
                .Append(" · Güncellenen: ").Append(report.Updated).Append(" · Oluşan staging görevi: ")
                .Append(report.Changes.Sum(row => row.TaskIds.Length)).Append("</p>");
            html.Append("<p>Kentico işlem kullanıcısı: <code>").Append(E(report.ExecutingUser))
                .Append("</code> · Etkin staging hedefleri: ").Append(E(string.Join(", ", report.TargetServers))).Append("</p>");
            if (report.Applied) html.Append("<p class=\"ok\">İşlem tamamlandı. Aşağıdaki kaydedilen etiketler ve staging görev ID'leri veritabanından doğrulandı.</p>");
            else if (!report.RolledBack) html.Append("<p>Önizleme: veritabanına yazılmadı. Her kelimenin ilk harfi büyük, diğer harfleri küçük olur; ATM korunur.</p>");
            foreach (var error in report.Errors) html.Append("<p class=\"error\">").Append(E(error)).Append("</p>");
            foreach (var culture in Cultures)
                html.Append("<p>").Append(E(culture)).Append(" değişiklik sayısı: ")
                    .Append(report.Changes.Count(row => row.Culture.Equals(culture, StringComparison.OrdinalIgnoreCase))).Append("</p>");
            html.Append("<div class=\"scroll\"><table><thead><tr><th>DocumentID / NodeID</th><th>Kültür</th><th>Sayfa yolu</th><th>Önce</th><th>Yeni etiket</th><th>Kaydedilen etiket</th><th>Durum / staging TaskID</th></tr></thead><tbody>");
            foreach (var row in report.Changes)
            {
                var status = report.Applied ? "Güncellendi · " + string.Join(", ", row.TaskIds) :
                    report.RolledBack ? "Geri alındı" : row.Blocker ?? "Değişecek";
                html.Append("<tr><td>").Append(row.DocumentId).Append(" / ").Append(row.NodeId).Append("</td><td>")
                    .Append(E(row.Culture)).Append("</td><td><code>").Append(E(row.Path))
                    .Append("</code></td><td class=\"label\">").Append(E(row.Before)).Append("</td><td class=\"label\">")
                    .Append(E(row.After)).Append("</td><td class=\"label\">").Append(E(row.Actual ?? "—"))
                    .Append("</td><td>").Append(E(status)).Append("</td></tr>");
            }
            html.Append("</tbody></table></div>");
            if (!report.Applied && report.Errors.Count == 0 && report.Changes.Count > 0 && planToken != null)
            {
                var tokens = antiforgery.GetAndStoreTokens(HttpContext);
                html.Append("<form method=\"post\" action=\"").Append(E(Url.Action(nameof(Apply))))
                    .Append("\"><input type=\"hidden\" name=\"").Append(E(tokens.FormFieldName)).Append("\" value=\"")
                    .Append(E(tokens.RequestToken)).Append("\"><input type=\"hidden\" name=\"planToken\" value=\"")
                    .Append(E(planToken)).Append("\"><button type=\"submit\">Listedeki ").Append(report.Changes.Count)
                    .Append(" butonu güncelle ve staging görevlerini oluştur</button></form>");
            }
            html.Append("<p><a href=\"").Append(E(Url.Action(nameof(Index)))).Append("\">Önizlemeyi yenile</a></p>")
                .Append("<p>Tüm değişiklikler listelenir. Bu araç staging hedeflerine gönderim başlatmaz.</p></body></html>");
            return new ContentResult { Content = html.ToString(), ContentType = "text/html; charset=utf-8", StatusCode = statusCode };
        }

        private bool IsLocalDevelopment()
        {
            var ip = HttpContext.Connection.RemoteIpAddress;
            if (ip != null && ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            return environment.IsDevelopment() && ip != null && IPAddress.IsLoopback(ip);
        }

        private static string E(string value) => WebUtility.HtmlEncode(value ?? string.Empty);

        // Kept in this file so copying the controller does not require another project/class.
        public static class ButtonLabelCase
        {
            private static readonly Regex AtmWord = new Regex(
                @"(?<![\p{L}\p{M}\p{N}_])atm(?![\p{L}\p{M}\p{N}_])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            public static bool IsAllUppercase(string value)
            {
                if (string.IsNullOrWhiteSpace(value)) return false;
                var hasLetter = false;
                for (var index = 0; index < value.Length; index++)
                {
                    if (char.IsLetter(value, index))
                    {
                        hasLetter = true;
                        if (!char.IsUpper(value, index)) return false;
                    }
                    if (char.IsSurrogatePair(value, index)) index++;
                }
                return hasLetter;
            }

            public static bool TryConvert(string value, string cultureName, out string converted)
            {
                converted = value;
                if (!IsAllUppercase(value)) return false;
                var textInfo = CultureInfo.GetCultureInfo(cultureName).TextInfo;
                // Lower first because ToTitleCase preserves entirely uppercase words.
                var title = textInfo.ToTitleCase(textInfo.ToLower(value));
                converted = AtmWord.Replace(title, "ATM");
                return !string.Equals(value, converted, StringComparison.Ordinal);
            }
        }

        private sealed class Plan
        {
            public UpdateReport Report { get; } = new UpdateReport();
            public TreeProvider Tree { get; set; }
            public List<PlannedChange> Changes { get; } = new List<PlannedChange>();
        }
        private sealed class PlannedChange
        {
            public TreeNode Page { get; set; }
            public ChangedRow Row { get; set; }
            public int PreviousTaskId { get; set; }
        }
        private sealed class UpdateReport
        {
            public int SiteId { get; set; }
            public string SiteName { get; set; }
            public string ExecutingUser { get; set; }
            public int Total { get; set; }
            public int Updated { get; set; }
            public bool Applied { get; set; }
            public bool RolledBack { get; set; }
            public string[] TargetServers { get; set; } = Array.Empty<string>();
            public List<string> Errors { get; } = new List<string>();
            public List<ChangedRow> Changes { get; } = new List<ChangedRow>();
        }
        private sealed class ChangedRow
        {
            public int DocumentId { get; set; }
            public int NodeId { get; set; }
            public string Culture { get; set; }
            public string Path { get; set; }
            public string Before { get; set; }
            public string After { get; set; }
            public string Actual { get; set; }
            public string Blocker { get; set; }
            public int[] TaskIds { get; set; } = Array.Empty<int>();
        }
        public sealed class PreviewSeal
        {
            public int SiteId { get; set; }
            public string Fingerprint { get; set; }
            public DateTimeOffset ExpiresAtUtc { get; set; }
        }
    }
}
