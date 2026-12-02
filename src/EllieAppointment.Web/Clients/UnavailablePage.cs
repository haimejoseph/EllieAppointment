namespace EllieAppointment.Web.Clients;

/// <summary>
/// What a suspended or cancelled client's site shows on every page, including private links. Plain HTML with
/// nothing from the client's data, so it works however the client's settings look.
/// </summary>
internal static class UnavailablePage
{
    public const string Html = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="robots" content="noindex">
        <title>Temporarily unavailable</title>
        </head>
        <body style="margin:0;font-family:system-ui,-apple-system,'Segoe UI',Roboto,Arial,sans-serif;background:#f3f4f6;color:#1f2937">
        <main style="max-width:480px;margin:12vh auto;padding:32px 24px;background:#fff;border-radius:12px;text-align:center">
        <h1 style="font-size:1.4rem;margin:0 0 12px">This site is temporarily unavailable</h1>
        <p style="margin:0;line-height:1.5">Online appointments are not available right now. Please contact the business directly, or check back later.</p>
        </main>
        </body>
        </html>
        """;
}
