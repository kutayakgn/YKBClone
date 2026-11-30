using System;
using System.Collections.Generic;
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

        var path = context.Request.Path;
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

                if (rules.TryGetValue(Key(path), out var target) && target.HasValue)
                    response.Redirect(pathBase.Add(target).ToUriComponent(), permanent: true);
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

    private async Task<Dictionary<string, PathString>> LoadRulesAsync(
        CacheSettings settings, CancellationToken cancellationToken)
    {
        if (settings.Cached)
            settings.CacheDependency = CacheHelper.GetCacheDependency(
                "customtableitem." + TableClassName.ToLowerInvariant() + "|all");

        var rows = await CustomTableItemProvider.GetItems(TableClassName)
            .Columns("[From]", "[To]")
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
        var rules = new Dictionary<string, PathString>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (!TryReadPath(row.GetValue("From") as string, out var from)
                || !TryReadPath(row.GetValue("To") as string, out var to))
                continue;

            var key = Key(from);
            // An ambiguous source or a self-redirect should keep the original 404.
            if (rules.ContainsKey(key) || rules.Comparer.Equals(key, Key(to)))
                rules[key] = PathString.Empty;
            else
                rules.Add(key, to);
        }
        return rules;
    }

    internal static string Key(PathString path) => path.ToUriComponent().TrimEnd('/');

    internal static bool TryReadPath(string? value, out PathString path)
    {
        path = PathString.Empty;
        value = value?.Trim();
        if (string.IsNullOrEmpty(value) || value[0] != '/')
            return false;

        var decoded = PathString.FromUriComponent(value);
        var text = decoded.Value!;
        if (text.StartsWith("//", StringComparison.Ordinal) || text.Contains('\\')
            || text.Contains('?') || text.Contains('#') || Array.Exists(text.ToCharArray(), char.IsControl))
            return false;

        foreach (var segment in text.Split('/'))
            if (segment == "." || segment == "..")
                return false;

        path = decoded;
        return true;
    }
}
