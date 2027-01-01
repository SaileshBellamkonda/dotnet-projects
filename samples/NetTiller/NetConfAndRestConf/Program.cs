// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using IContainer = GoldBull.Berth.Containers.IContainer;

namespace GoldBull.NetTiller.NetConfAndRestConf;

/// <summary>Entry point of the model-driven sample: NETCONF over TLS and RESTCONF against real servers in containers.</summary>
[SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters", Justification = "A console sample prints English text.")]
internal static class Program
{
	private const string CONTACT = "noc@example.com";

	private static async Task<int> Main()
	{
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(10));
		try
		{
			bool passed = await NetConfAsync(limit.Token).ConfigureAwait(false);
			passed &= await RestConfAsync(limit.Token).ConfigureAwait(false);
			Console.WriteLine(passed ? "Both protocols behaved as expected." : "A step did not behave as expected.");
			return passed ? 0 : 1;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			await Console.Error.WriteLineAsync($"{exception.GetType().Name}: {exception.Message}").ConfigureAwait(false);
			return 1;
		}
	}

	private static async Task<bool> NetConfAsync(CancellationToken cancellationToken)
	{
		Console.WriteLine($"NETCONF: starting {NetConfServer.IMAGE} ...");
		using RunCertificates certificates = new(NetConfServer.USER);
		IContainer container = NetConfServer.Build(certificates);
		await using ConfiguredAsyncDisposable removal = container.ConfigureAwait(false);
		await container.StartAsync(cancellationToken).ConfigureAwait(false);

		ServiceCollection services = new();
		_ = services
			// The device has no command line here: it is reached by its management protocol only.
			.AddNetTiller(static options => options.DeviceType = "endpoint_only")
			.UseNetConfProtocol(options =>
			{
				options.Tls.TrustMode = NetConfTrustMode.PinnedOnly;
				options.Tls.ServerCertificatePins.Add(certificates.ServerPin);
			});
		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(false);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		DeviceTarget target = Target(container.Hostname, container.GetMappedPublicPort(NetConfServer.PORT), NetConfServer.USER, certificates);
		NetConfFilter filter = new() { Subtree = $"""<system xmlns="{NetConfServer.NAMESPACE}"/>""" };
		NetConfEditRequest edit = new() { ConfigXml = $"""<system xmlns="{NetConfServer.NAMESPACE}"><contact>{CONTACT}</contact></system>""" };

		NetConfCapabilities capabilities = await client.GetCapabilitiesAsync(target, cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"1. The server announces {capabilities.Models.Count} YANG modules.");

		Console.WriteLine("2. A dry run of an edit plans it and sends nothing.");
		NetConfResult plan = await client.ApplyChangeAsync(target, edit with { DryRun = true }, cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"   planned: {plan.PlannedText}");
		NetConfResult before = await client.GetConfigAsync(target, NetConfDatastore.Running, filter, cancellationToken).ConfigureAwait(false);

		Console.WriteLine("3. The edit goes to the candidate datastore and is committed.");
		_ = await client.ApplyChangeAsync(target, edit, cancellationToken).ConfigureAwait(false);
		NetConfResult after = await client.GetConfigAsync(target, NetConfDatastore.Running, filter, cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"   running: {after.Xml}");

		return !Holds(before.Xml) && Holds(after.Xml);
	}

	private static async Task<bool> RestConfAsync(CancellationToken cancellationToken)
	{
		Console.WriteLine($"RESTCONF: starting {RestConfServer.IMAGE} ...");
		using RunCertificates certificates = new(RestConfServer.USER);
		IContainer container = RestConfServer.Build(certificates);
		await using ConfiguredAsyncDisposable removal = container.ConfigureAwait(false);
		await container.StartAsync(cancellationToken).ConfigureAwait(false);

		ServiceCollection services = new();
		_ = services
			.AddNetTiller(static options => options.DeviceType = "endpoint_only")
			.UseRestConfProtocol(options =>
			{
				options.AuthenticationMode = RestConfAuthenticationMode.Certificate;
				options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
				options.Tls.ServerCertificatePins.Add(certificates.ServerPin);
			});
		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(false);
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();

		DeviceTarget target = Target(container.Hostname, container.GetMappedPublicPort(RestConfServer.PORT), RestConfServer.USER, certificates);

		// The model of the example has one node that can be created and deleted: the presence container hello/world.
		RestConfRequest resource = new() { Path = "clixon-hello:hello/world" };
		RestConfRequest write = resource with { Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"clixon-hello:world":{}}""" } };

		RestConfResponse server = await client.GetAsync(target, new RestConfRequest { Path = "clixon-restconf:restconf" }, cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"1. GET of the server settings: {server.StatusCode} {server.Payload?.Content}");

		Console.WriteLine("2. A dry run of a PUT plans it and sends nothing.");
		RestConfResponse plan = await client.PutAsync(target, write with { DryRun = true }, cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"   planned: {plan.PlannedText}");
		RestConfResponse before = await client.GetAsync(target, resource, cancellationToken).ConfigureAwait(false);

		Console.WriteLine("3. PUT, GET and DELETE of the resource.");
		RestConfResponse put = await client.PutAsync(target, write, cancellationToken).ConfigureAwait(false);
		RestConfResponse written = await client.GetAsync(target, resource, cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"   PUT {put.StatusCode}, then GET {written.StatusCode} {written.Payload?.Content}");
		RestConfResponse removed = await client.DeleteAsync(target, resource, cancellationToken).ConfigureAwait(false);
		RestConfResponse after = await client.GetAsync(target, resource, cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"   DELETE {removed.StatusCode}, then found={after.Found}");

		return server.Found && !before.Found && written.Found && !after.Found;
	}

	private static bool Holds(string? xml) => xml?.Contains(CONTACT, StringComparison.Ordinal) == true;

	private static DeviceTarget Target(string host, int port, string user, RunCertificates certificates) => new(host)
	{
		Port = port,
		Credentials = new DeviceCredentials { Username = user, ClientCertificatePem = certificates.ClientPem, ClientCertificateKeyPem = certificates.ClientKeyPem },
	};
}
