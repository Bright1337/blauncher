using McLauncher.Installation;
using McLauncher.Platform;
using McLauncher.Updates;

static void Check(bool success, string message)
{
    if (!success) throw new Exception(message);
}

var root = Directory.CreateTempSubdirectory("launcher-check-");
try
{
    var source = Path.Combine(root.FullName, "download");
    File.WriteAllText(source, "sample executable");
    var state = Path.Combine(root.FullName, "state");
    var folder = Path.Combine(root.FullName, "custom location");
    var instances = Path.Combine(root.FullName, "external instances");
    var config = new LauncherConfig(folder, instances, JavaPolicy.PreferSystem);
    var starts = new List<string>();
    var service = new InstallationService(source, state, starts.Add);
    Check(service.Read() == null, "First run");
    Check(await service.InstallAsync(config), "Handoff");
    var target = starts.Single();
    Check(File.ReadAllText(target) == "sample executable", "Copy");
    Check(Directory.Exists(instances) && Directory.Exists(Path.Combine(folder, "java")), "Folders");
    Check(service.Read() == config && service.Redirect(config), "Relaunch");
    var installed = new InstallationService(target, state, starts.Add);
    Check(!installed.Redirect(installed.Read()!) && starts.Count == 2, "Redirect loop");

    JavaRuntime[] system = [new("1.8.0", "legacy"), new("21.0.2", "modern")];
    Check(config.ResolveJava(21, system, "java") == "modern", "Matching Java");
    Check(config.ResolveJava(8, system, "java") == "legacy", "Legacy Java");
    Check(config.ResolveJava(17, system, "java") == Path.Combine(folder, "java", "17", "bin", "java"), "Fallback");
    Check((config with { Java = JavaPolicy.SystemOnly }).ResolveJava(17, system, "java") == null, "Missing Java");
    Check((config with { Java = JavaPolicy.ManagedOnly }).ResolveJava(21, system, "java") != "modern", "Managed");

    File.Delete(target);
    Check(service.Read() == null, "Stale marker");
    try
    {
        await service.InstallAsync(config);
        throw new Exception("Overwrote existing config");
    }
    catch (IOException) { }
    Check(!File.Exists(target) && File.Exists(Path.Combine(folder, "config.json")), "Rollback");
    Console.WriteLine("Installer checks passed.");
    foreach (var (body, expected) in new (string, string?)[]
    {
        ("""{"tag_name":"v1.10.0"}""", "v1.10.0"),
        ("""{"tag_name":"2.0.0"}""", "2.0.0"),
        ("""{"tag_name":"v1.9.0"}""", null),
        ("""{"tag_name":"v1.8.9"}""", null),
        ("""{"tag_name":"v2.0.0","prerelease":true}""", null),
        ("""{"tag_name":"v2.0.0","draft":true}""", null),
        ("""{"tag_name":"invalid"}""", null),
        ("bad json", null), ("404", null), ("offline", null)
    })
    {
        var handler = new ReleaseResponse(body);
        using var client = new HttpClient(handler);
        var updates = new GitHubUpdates(client, new Version(1, 9, 0, 0), null);
        Check(await updates.LatestUpdate == expected, body);
        Check(await updates.LatestUpdate == expected && handler.Count == 1, "Cached check");
    }
    Console.WriteLine("Release checks passed.");
}
finally
{
    root.Delete(recursive: true);
}

sealed class ReleaseResponse(string body) : HttpMessageHandler
{
    public int Count { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Count++;
        if (request.RequestUri?.AbsolutePath != "/repos/Bright1337/blauncher/releases/latest")
            throw new Exception("Unexpected release URL");
        if (body == "offline") throw new HttpRequestException();
        return Task.FromResult(new HttpResponseMessage(body == "404"
            ? System.Net.HttpStatusCode.NotFound : System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(body)
        });
    }
}
