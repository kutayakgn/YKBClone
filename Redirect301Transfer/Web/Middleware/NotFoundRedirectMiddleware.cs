using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CMS.CustomTables;
using CMS.Helpers;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace YkbYapikredi.Web.Middleware;

public sealed class NotFoundRedirectMiddleware
{
    public const string TableClassName = "YkbYapikredi.Redirect301";

    private readonly RequestDelegate next;
    private readonly IProgressiveCache cache;
    private readonly ILogger<NotFoundRedirectMiddleware> logger;

    public NotFoundRedirectMiddleware(RequestDelegate next, IProgressiveCache cache,
        ILogger<NotFoundRedirectMiddleware> logger)
    {
        this.next = next;
        this.cache = cache;
        this.logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Features.Get<IStatusCodeReExecuteFeature>() != null)
        {
            await next(context);
            return;
        }

        var requestUrl = new RedirectUrl(context.Request.Path, context.Request.QueryString.Value ?? "");
        var pathBase = context.Request.PathBase;
        var response = context.Response;
        var checkedRedirect = false;

        async Task CheckRedirectAsync()
        {
            if (checkedRedirect || response.StatusCode != StatusCodes.Status404NotFound)
                return;

            checkedRedirect = true;
            try
            {
                var rules = await cache.LoadAsync(LoadRulesAsync,
                    new CacheSettings(60, nameof(NotFoundRedirectMiddleware), TableClassName),
                    context.RequestAborted);

                if (!rules.TryGetValue(requestUrl, out var target) && requestUrl.Query.Length > 0)
                    rules.TryGetValue(new RedirectUrl(requestUrl.Path, ""), out target);

                if (target is RedirectUrl destination && destination != requestUrl)
                    response.Redirect(pathBase.Add(destination.Path).ToUriComponent() + destination.Query,
                        permanent: true);
            }
            catch (Exception ex) when (!context.RequestAborted.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not read redirect rules from {Table}.", TableClassName);
            }
        }

        // Covers endpoints that start writing a 404 body before returning.
        response.OnStarting(CheckRedirectAsync);
        await next(context);

        // For a bare 404, decide before the outer status-code middleware renders its page.
        if (!response.HasStarted)
            await CheckRedirectAsync();
    }

    private async Task<Dictionary<RedirectUrl, RedirectUrl?>> LoadRulesAsync(
        CacheSettings settings, CancellationToken cancellationToken)
    {
        if (settings.Cached)
            settings.CacheDependency = CacheHelper.GetCacheDependency(
                "customtableitem." + TableClassName.ToLowerInvariant() + "|all");

        var rows = await CustomTableItemProvider.GetItems(TableClassName)
            .Columns("[From]", "[To]")
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
        var rules = new Dictionary<RedirectUrl, RedirectUrl?>();
        foreach (var row in rows)
        {
            if (!TryReadSourcePath(row.GetValue("From") as string, out var from)
                || !TryReadPath(row.GetValue("To") as string, out var to))
                continue;

            // An ambiguous source or a self-redirect should keep the original 404.
            if (from == to || !rules.TryAdd(from, to))
                rules[from] = null;
        }
        return rules;
    }

    // PathString compares paths case-insensitively. Query text uses ordinal equality.
    internal readonly record struct RedirectUrl(PathString Path, string Query);

    internal static bool TryReadSourcePath(string? value, out RedirectUrl path)
    {
        value = value?.Trim();
        if (!string.IsNullOrEmpty(value) && value[0] != '/' &&
            !Uri.TryCreate(value, UriKind.Absolute, out _))
            value = "/" + value;

        return TryReadPath(value, out path);
    }

    internal static bool TryReadPath(string? value, out RedirectUrl path)
    {
        path = default;
        value = value?.Trim();
        if (string.IsNullOrEmpty(value) || value[0] != '/' || value.Contains('#')
            || Array.Exists(value.ToCharArray(), char.IsControl))
            return false;

        int separator = value.IndexOf('?');
        var decoded = PathString.FromUriComponent(separator < 0 ? value : value.Substring(0, separator));
        var text = decoded.Value!;
        if (text.StartsWith("//", StringComparison.Ordinal) || text.Contains('\\')
            || text.Contains('?') || text.Contains('#') || Array.Exists(text.ToCharArray(), char.IsControl))
            return false;

        foreach (var segment in text.Split('/'))
            if (segment == "." || segment == "..")
                return false;

        // Keep delimiters, repeated parameters and existing percent escapes intact.
        var query = separator < 0 ? "" : Regex.Replace(value.Substring(separator), @"[^!-~]+",
            match => Uri.EscapeDataString(match.Value));
        path = new RedirectUrl(decoded, query);
        return true;
    }
}
