// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// A real ASP.NET Core application that uses NetTiller the way a consumer of the standalone package does (the standalone guarantee: NetTiller never needs the workflow engine): plain dependency injection, options bound
/// from configuration and validated on start, a keyed credential domain, the bundled templates, and minimal endpoints. It has no workflow engine anywhere; the host tests start it
/// on a random loopback port.
/// </summary>
internal static class StandaloneApp
{
	/// <summary>The service key (and options name) of the second credential domain.</summary>
	public const string LAB_KEY = "lab";

	/// <summary>The device type the endpoints use.</summary>
	public const string DEVICE_TYPE = "cisco_ios";

	private const string STALL_COMMAND = "stall now";

	/// <summary>
	/// Builds the configuration of the two credential domains, in the flat key form an in-memory or environment configuration source uses. The SSH transport of a domain reads
	/// its own section, <c>{section}:Ssh</c>, whose host-key pins use the <c>host@port</c> key form because <c>:</c> is the configuration path separator.
	/// </summary>
	/// <param name="defaultPort">The SSH port of the server of the default domain.</param>
	/// <param name="labPort">The SSH port of the server of the lab domain.</param>
	/// <returns>The configuration entries.</returns>
	public static Dictionary<string, string?> Configuration(int defaultPort, int labPort)
	{
		Dictionary<string, string?> entries = new(StringComparer.Ordinal);
		(string Section, string User, string Password)[] domains = [("NetTiller", ScriptedCredentials.USER, ScriptedCredentials.PASSWORD), ("NetTiller:Lab", ScriptedCredentials.LAB_USER, ScriptedCredentials.LAB_PASSWORD)];
		foreach ((string section, string user, string password) in domains)
		{
			entries[$"{section}:Username"] = user;
			entries[$"{section}:Password"] = password;
			entries[$"{section}:PrivilegedModeSecret"] = ScriptedCredentials.SECRET;
			entries[$"{section}:DeviceType"] = DEVICE_TYPE;
			entries[$"{section}:Ssh:HostKeyVerification"] = "Strict";
			entries[$"{section}:ConnectionTimeout"] = "00:00:15";
			entries[$"{section}:ReadTimeout"] = "00:00:15";
			entries[$"{section}:SessionAcquireTimeout"] = "00:00:10";
			entries[$"{section}:SessionCloseTimeout"] = "00:00:02";

			// Both servers are pinned in both domains, so a domain that must not log in to the other's server is refused by its account, not by a missing pin.
			foreach (int port in (int[])[defaultPort, labPort])
			{
				entries[$"{section}:Ssh:HostKeyFingerprints:{ScriptedSshServer.Host}@{port.ToString(CultureInfo.InvariantCulture)}"] = ScriptedSshServer.HostKeyFingerprintSha256;
			}
		}

		return entries;
	}

	/// <summary>Builds the application; the caller starts it.</summary>
	/// <param name="configuration">The configuration entries (see <see cref="Configuration(int, int)"/>).</param>
	/// <param name="aborts">Receives one entry for every request whose operation was cancelled because the HTTP request was aborted.</param>
	/// <returns>The built, not yet started, application, listening on an ephemeral loopback port once it starts.</returns>
	public static WebApplication Build(IReadOnlyDictionary<string, string?> configuration, ConcurrentQueue<string> aborts)
	{
		ArgumentNullException.ThrowIfNull(configuration);
		ArgumentNullException.ThrowIfNull(aborts);

		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Configuration.AddInMemoryCollection(configuration);
		builder.Logging.ClearProviders();

		// The default credential domain, bound from the "NetTiller" section, with the SSH transport bound from "NetTiller:Ssh", plus the bundled templates for parsing.
		builder.Services.AddNetTiller("NetTiller", validateOptionsOnStart: true).ConfigureDrivers(static drivers => drivers.AddEveryDriver()).UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true).UseTextExtractTemplates(static templates => templates.AddEveryTemplate());

		// A second credential domain: options name == service key == "lab", resolved with [FromKeyedServices("lab")], with its own host-key pins.
		builder.Services.AddNetTiller("NetTiller:Lab", serviceKey: LAB_KEY, validateOptionsOnStart: true).UseSshProtocol("NetTiller:Lab:Ssh", validateOptionsOnStart: true);
		builder.Services.AddHealthChecks();

		WebApplication app = builder.Build();
		app.MapHealthChecks("/health");
		app.MapGet("/drivers", static (DeviceDriverRegistry registry) => Results.Ok(registry.DeviceTypes));
		app.MapPost("/devices/{host}/show", (string host, int port, ShowRequest body, INetTillerClient client, HttpContext http) =>
			ShowAsync(client, host, port, body, http.RequestAborted));
		app.MapPost("/lab/devices/{host}/show", (string host, int port, ShowRequest body, [FromKeyedServices(LAB_KEY)] INetTillerClient lab, HttpContext http) =>
			ShowAsync(lab, host, port, body, http.RequestAborted));
		app.MapGet("/devices/{host}/config", async (string host, int port, INetTillerClient client, HttpContext http) =>
		{
			try
			{
				ConfigSnapshot snapshot = await client.GetConfigAsync(new DeviceTarget(host, port, DEVICE_TYPE), ConfigSource.Running, http.RequestAborted);
				return Results.Ok(new { text = snapshot.Text, sha256 = snapshot.Sha256, isRedacted = snapshot.IsRedacted, source = snapshot.Source.ToString(), deviceType = snapshot.DeviceType });
			}
			catch (NetTillerException ex)
			{
				return Failure(ex);
			}
		});
		app.MapGet("/devices/{host}/probe", async (string host, int port, INetTillerClient client, HttpContext http) =>
		{
			DeviceProbeResult probe = await client.TestConnectionAsync(new DeviceTarget(host, port, DEVICE_TYPE), http.RequestAborted);
			return Results.Ok(new { connected = probe.Connected, prompt = probe.Prompt, serverVersion = probe.ServerVersion, hostKey = probe.HostKeyName, fingerprint = probe.HostKeyFingerprintSha256, error = probe.Error, errorKind = probe.ErrorKind });
		});
		app.MapGet("/stall/{host}", async (string host, int port, INetTillerClient client, HttpContext http) =>
		{
			try
			{
				_ = await client.SendCommandAsync(new DeviceTarget(host, port, DEVICE_TYPE), STALL_COMMAND, new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(60) }, http.RequestAborted);
				return Results.Ok("finished");
			}
			catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
			{
				aborts.Enqueue(STALL_COMMAND);
				return Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
			}
		});

		return app;
	}

	/// <summary>Gets the command the <c>/stall</c> endpoint runs, which a server that stalls on it never answers.</summary>
	public static string StallCommand => STALL_COMMAND;

	private static async Task<IResult> ShowAsync(INetTillerClient client, string host, int port, ShowRequest body, CancellationToken cancellationToken)
	{
		try
		{
			CommandResult result = await client.SendCommandAsync(
				new DeviceTarget(host, port, DEVICE_TYPE),
				body.Command,
				new CommandOptions { ParseOutput = body.Parse },
				cancellationToken);
			return Results.Ok(new
			{
				output = result.Output,
				prompt = result.Prompt,
				parsed = result.Parsed?.Select(static record => record.Values),
				parsedLists = result.Parsed?.Select(static record => record.ListValues),
				parseError = result.ParseError,
			});
		}
		catch (NetTillerException ex)
		{
			return Failure(ex);
		}
	}

	private static IResult Failure(NetTillerException exception) =>
		Results.Json(new { error = exception.GetType().Name }, statusCode: StatusCodes.Status502BadGateway);

	/// <summary>The body of the show endpoints.</summary>
	/// <param name="Command">The command to run.</param>
	/// <param name="Parse">Whether to parse the output with the bundled templates.</param>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the minimal API model binder.")]
	internal sealed record ShowRequest(string Command, bool Parse);
}
