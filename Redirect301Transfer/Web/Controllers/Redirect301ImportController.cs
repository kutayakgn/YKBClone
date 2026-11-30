using System;
using System.Collections.Generic;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CMS.CustomTables;
using CMS.DataEngine;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using YkbYapikredi.Web.Middleware;
using RedirectUrl = YkbYapikredi.Web.Middleware.NotFoundRedirectMiddleware.RedirectUrl;

namespace YkbYapikredi.Web.Controllers;

[Route("local-tools/redirect301-import")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class Redirect301ImportController : Controller
{
    private const string Table = NotFoundRedirectMiddleware.TableClassName;
    private static readonly object ImportLock = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly IWebHostEnvironment environment;

    public Redirect301ImportController(IWebHostEnvironment environment)
    {
        this.environment = environment;
    }

    private bool IsLocalDevelopment()
    {
        var address = HttpContext.Connection.RemoteIpAddress;
        if (address?.IsIPv4MappedToIPv6 == true)
            address = address.MapToIPv4();
        return environment.IsDevelopment() && address != null && IPAddress.IsLoopback(address);
    }

    [HttpGet]
    public IActionResult Index([FromServices] IAntiforgery antiforgery)
    {
        if (!IsLocalDevelopment())
            return NotFound();

        var token = antiforgery.GetAndStoreTokens(HttpContext);
        return Content("<!doctype html><html lang='tr'><meta charset='utf-8'>" +
            "<title>301 yönlendirme aktarımı</title><h1>301 yönlendirme aktarımı</h1>" +
            $"<p>wwwroot/redirects.json içindeki yeni kayıtlar {Table} tablosuna eklenecek.</p>" +
            "<form method='post'><input type='hidden' name='" + WebUtility.HtmlEncode(token.FormFieldName) +
            "' value='" + WebUtility.HtmlEncode(token.RequestToken) +
            "'><button type='submit'>Yönlendirmeleri aktar</button></form></html>",
            "text/html; charset=utf-8");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Import(CancellationToken cancellationToken)
    {
        if (!IsLocalDevelopment())
            return NotFound();

        var file = environment.WebRootFileProvider.GetFileInfo("redirects.json");
        if (!file.Exists)
            return NotFound(new { hata = "wwwroot/redirects.json bulunamadı." });

        List<RedirectRow?>? rows;
        try
        {
            using var stream = file.CreateReadStream();
            rows = await JsonSerializer.DeserializeAsync<List<RedirectRow?>>(stream, JsonOptions,
                cancellationToken: cancellationToken);
        }
        catch (JsonException ex)
        {
            return BadRequest(new { hata = "From ve To metin alanlarından oluşan bir JSON dizisi bekleniyor.", konum = ex.Path });
        }
        if (rows == null)
            return BadRequest(new { hata = "JSON kökünde bir dizi bekleniyor." });

        var unique = new Dictionary<RedirectUrl, RedirectRow>();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row == null || !NotFoundRedirectMiddleware.TryReadSourcePath(row.From, out var from)
                || !NotFoundRedirectMiddleware.TryReadPath(row.To, out var to)
                || row.From!.Trim().Length > 512 || row.To!.Trim().Length > 512)
                return BadRequest(new { sira = i + 1, hata = "From ve To en fazla 512 karakterlik geçerli site içi path olmalı." });

            if (from == to)
                return BadRequest(new { sira = i + 1, hata = "Kaynak kendisine yönleniyor." });

            if (!unique.TryAdd(from, row) &&
                !string.Equals(unique[from].To!.Trim(), row.To.Trim(), StringComparison.Ordinal))
                return BadRequest(new { sira = i + 1, row.From, hata = "JSON içinde aynı kaynak için farklı hedefler var." });
        }

        lock (ImportLock)
        {
            using var transaction = new CMSTransactionScope();
            var existing = new HashSet<RedirectUrl>();
            foreach (var item in CustomTableItemProvider.GetItems(Table).Columns("[From]"))
                if (NotFoundRedirectMiddleware.TryReadSourcePath(item.GetValue("From") as string, out var from))
                    existing.Add(from);

            int inserted = 0;
            foreach (var pair in unique)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (existing.Contains(pair.Key))
                    continue;

                var item = CustomTableItem.New(Table);
                item.SetValue("From", pair.Value.From!.Trim());
                item.SetValue("To", pair.Value.To!.Trim());
                item.Insert();
                inserted++;
            }
            transaction.Commit();
            return Ok(new { toplam = rows.Count, eklenen = inserted, tablodaMevcut = unique.Count - inserted,
                dosyadaTekrar = rows.Count - unique.Count });
        }
    }

    public sealed class RedirectRow
    {
        public string? From { get; set; }
        public string? To { get; set; }
    }
}
