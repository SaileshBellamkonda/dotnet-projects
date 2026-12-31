// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Runtime.CompilerServices;

using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

// The smoke host of the ASP.NET Core integration. Exit code 0: it printed the lines of expected-output.txt. 1: it printed others. 3: "expect-native" was given and the program is not running as native code.
// The lines on standard output are the same in every build mode.
bool expectNative = args.Contains("expect-native", StringComparer.Ordinal);
if (expectNative && RuntimeFeature.IsDynamicCodeSupported)
{
	await Console.Error.WriteLineAsync("expect-native was given, but the program runs with dynamic code support: it is not a native-AOT build.").ConfigureAwait(false);
	return 3;
}

StringBuilder printed = new();
WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
NoteContext context = new();
builder.Services.AddLode(context);
builder.Services.AddHttpClient("self").AddLode(context);
WebApplication app = builder.Build();
app.MapPost("/notes", (LodeBody<Note> body) => LodeResults.Ok(body.Value));
app.MapPost("/full", (LodeBody<Note> body) => LodeResults.Ok(body.Value)).WithLodeOptions(o => o.Profile = LodeProfile.Full);
app.MapGet("/note", () => LodeResults.Ok(new Note("e", 5)));
await app.StartAsync().ConfigureAwait(false);

// Kestrel has the feature once it listens.
// A started Kestrel server always has this feature.
string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
using HttpClient client = new() { BaseAddress = new Uri(address) };

await PostAsync("/notes", "text: \"a\"; count: 1", "application/vnd.goldbull.lode").ConfigureAwait(false);
await PostAsync("/full", "text: \"b\"; count: (1 + 1)", "application/vnd.goldbull.lode").ConfigureAwait(false);
await PostAsync("/notes", "text: \"a\"; count: \"x\"", "application/vnd.goldbull.lode").ConfigureAwait(false);
await PostAsync("/notes", "text: \"a\"; count: 1", "text/plain").ConfigureAwait(false);
await PostAsync("/notes", "text: \"a\"; count: 1", "application/vnd.goldbull.lode", "application/json").ConfigureAwait(false);

// The client package against the same endpoints: the registered client, its extensions and the Refit serializer.
using HttpClient registered = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient("self");

// The address is known only once the server listens.
registered.BaseAddress = new Uri(address);

using HttpResponseMessage posted = await registered.PostAsLodeAsync("/notes", new Note("c", 3), context).ConfigureAwait(false);
Print($"client post {await posted.ReadFromLodeAsync<Note>(context).ConfigureAwait(false)}");
Print($"client get {await registered.GetFromLodeAsync<Note>("/note", context).ConfigureAwait(false)}");
try
{
	await registered.GetFromLodeAsync<Note>("/missing", context).ConfigureAwait(false);
}
catch (LodeHttpException exception)
{
	Print($"client failure {(int?)exception.StatusCode}");
}

LodeContentSerializer serializer = new(context);
using HttpContent content = serializer.ToHttpContent(new Note("d", 4));
Print($"serializer {await serializer.FromHttpContentAsync<Note>(content).ConfigureAwait(false)}");

await app.StopAsync().ConfigureAwait(false);

using Stream resource = typeof(Note).Assembly.GetManifestResourceStream("expected-output.txt") ?? throw new InvalidOperationException("The expected lines are not embedded.");
using StreamReader expected = new(resource);
string wanted = (await expected.ReadToEndAsync().ConfigureAwait(false)).ReplaceLineEndings("\n");
if (!string.Equals(printed.ToString(), wanted, StringComparison.Ordinal))
{
	await Console.Error.WriteLineAsync("The output differs from expected-output.txt.").ConfigureAwait(false);
	return 1;
}

return 0;

async Task PostAsync(string path, string document, string contentType, string? accept = null)
{
	using HttpRequestMessage request = new(HttpMethod.Post, path) { Content = new StringContent(document) };
	request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
	if (accept is not null)
	{
		request.Headers.TryAddWithoutValidation("Accept", accept);
	}

	using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);
	string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
	string line = string.Create(CultureInfo.InvariantCulture, $"{path} {(int)response.StatusCode} {body}");
	Print(line);
}

void Print(string line)
{
	Console.WriteLine(line);
	printed.Append(line).Append('\n');
}
