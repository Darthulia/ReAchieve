using Microsoft.Extensions.Configuration;
using ReAchieve.RealAccountCheck;

// THROW-AWAY TOOL (issue #10): run by the owner by hand, never by CI or a test. See the README beside this file.
// Everything printed goes through ReportFormatter and OutputScrubber. Exceptions are reported by type name only.

var parsed = CheckOptions.Parse(args);
if (parsed.Options is not { } options)
{
    Console.Error.WriteLine(parsed.Error);
    Console.Error.WriteLine(CheckOptions.Usage);
    return 1;
}

// Same sources as the Web app: User Secrets (same id as the Web project) and environment variables (Steam__ApiKey,
// Steam__SteamId), environment variables winning.
// Built inside the try: a malformed secrets file then gives a short message (type name only), not a stack trace.
try
{
    var configuration = new ConfigurationBuilder()
        .AddUserSecrets(typeof(CheckOptions).Assembly, optional: true)
        .AddEnvironmentVariables()
        .Build();

    await using var host = CheckHost.Build(configuration, options);
    var report = await host.RunAsync(CancellationToken.None);
    Console.WriteLine(ReportFormatter.Format(report, host.Scrubber));
    return report.Calls.Count == 0 ? 2 : 0;
}
catch (Exception ex)
{
    // Never print ex.Message or ex.ToString(): they could carry a URL.
    Console.Error.WriteLine("The check stopped with an unexpected error of type " + ex.GetType().Name + ".");
    return 3;
}
