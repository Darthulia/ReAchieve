namespace ReAchieve.Web.Hosting;

/// <summary>
/// The answers to failed requests (#45): fixed text only, so no stack trace, address or secret can show. Plain HTML
/// rather than a component, because the layout reads the database, which may be what failed.
/// </summary>
public static class FriendlyErrorPages
{
    public static void UseFriendlyErrorPages(this WebApplication app)
    {
        // Inside the developer exception page that Development puts first, so this one answers.
        app.UseExceptionHandler(errors => errors.Run(context => WriteAsync(
            context, "Something went wrong", "The page could not be shown. The log file has the details.")));

        app.UseStatusCodePages(status => status.HttpContext.Response.StatusCode == StatusCodes.Status404NotFound
            ? WriteAsync(status.HttpContext, "Page not found", "There is no page at this address.")
            : WriteAsync(status.HttpContext, "Something went wrong", "The request could not be handled."));
    }

    private static Task WriteAsync(HttpContext context, string title, string text)
    {
        context.Response.ContentType = "text/html; charset=utf-8";
        return context.Response.WriteAsync($"""
            <!DOCTYPE html>
            <html lang="en">
            <head><meta charset="utf-8"><title>{title}</title></head>
            <body><h1>{title}</h1><p>{text}</p><p><a href="/">Back to Home</a></p></body>
            </html>
            """);
    }
}
