// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.NetTiller.Core.Governance;
using GoldBull.NetTiller.Testing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.NetConf.Live;

/// <summary>
/// The smoke rows of the NETCONF client against a Netopeer2 server, over pinned TLS and through the public API. The write rows change one free-text leaf of a module that the fixture installs in its
/// throwaway container, always after a dry run.
/// </summary>
/// <remarks>The class is of both container categories: <c>Docker</c> because it starts a container, <c>ContainerLab</c> because it belongs to the smoke tier that only an explicit run selects.</remarks>
/// <param name="server">The server of the class.</param>
[Trait("Category", "Docker")]
[Trait("Category", "ContainerLab")]
[Trait("Lab", "Netopeer2")]
public sealed class Netopeer2NetConfLiveTests(Netopeer2Target server) : IClassFixture<Netopeer2Target>
{
	/// <summary>The environment variable that, set to <c>true</c>, allows the row that waits for a confirmed commit to expire.</summary>
	internal const string REVERT_VARIABLE = "NETTILLER_IT_NETCONF_REVERT";

	private static readonly TimeSpan _revertTimeout = TimeSpan.FromSeconds(30);

	private static readonly NetConfFilter _smoke = new() { Subtree = $"<smoke xmlns=\"{Netopeer2Target.SMOKE_NAMESPACE}\"/>" };

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Verifies that the probe connects and authenticates over the pinned TLS connection.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task Probe_OverThePinnedConnection_Connects()
	{
		// Arrange
		NetConfLiveNode node = await server.RequireAsync();
		await using Session session = new(node);

		// Act
		DeviceProbeResult probe = await session.Client.ProbeAsync(node.Target, Token);

		// Assert
		Assert.True(probe.Connected, $"{probe.ErrorKind}: {probe.Error}");
	}

	/// <summary>Verifies that the hello of the server is read and lists the base capability (RFC 6241 section 8.1).</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task Capabilities_ListTheBaseCapability()
	{
		// Arrange
		NetConfLiveNode node = await server.RequireAsync();
		await using Session session = new(node);

		// Act
		NetConfCapabilities capabilities = await session.Client.GetCapabilitiesAsync(node.Target, Token);

		// Assert
		Assert.True(capabilities.Has("urn:ietf:params:netconf:base:1.1"));
		Assert.False(capabilities.Truncated);
	}

	/// <summary>Verifies that a small configuration subtree is read: the listen endpoints that the fixture configured.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task GetConfig_ReadsASubtree()
	{
		// Arrange
		NetConfLiveNode node = await server.RequireAsync();
		await using Session session = new(node);
		NetConfFilter filter = new() { Subtree = "<netconf-server xmlns=\"urn:ietf:params:xml:ns:yang:ietf-netconf-server\"><listen/></netconf-server>" };

		// Act
		NetConfResult result = await session.Client.GetConfigAsync(node.Target, NetConfDatastore.Running, filter, Token);

		// Assert
		Assert.Contains("default-tls", result.Xml, StringComparison.Ordinal);
	}

	/// <summary>Verifies a confirmed commit of one leaf: a dry run that changes nothing, the commit under a persist token, the read back and the confirmation, with no secret in any record.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task ConfirmedCommit_IsPlannedThenAppliedReadAndConfirmed()
	{
		// Arrange
		NetConfLiveNode node = await server.RequireAsync();
		await using Session session = new(node);
		await RequireConfirmedCommitAsync(session, node);
		string text = $"smoke-{Guid.NewGuid():N}";
		NetConfEditRequest change = Describe(text) with { PersistToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) };

		// Act and assert: the dry run plans and changes nothing.
		NetConfResult plan = await session.Client.ApplyConfirmedAsync(node.Target, change with { DryRun = true }, cancellationToken: Token);

		Assert.NotNull(plan.PlannedText);
		Assert.DoesNotContain(text, await ReadSmokeAsync(session, node), StringComparison.Ordinal);

		try
		{
			NetConfResult pending = await session.Client.ApplyConfirmedAsync(node.Target, change, cancellationToken: Token);
			Assert.Equal(change.PersistToken, pending.PersistId);
			Assert.Contains(text, await ReadSmokeAsync(session, node), StringComparison.Ordinal);

			_ = await session.Client.ConfirmCommitAsync(node.Target, pending.PersistId!, cancellationToken: Token);
			Assert.Contains(text, await ReadSmokeAsync(session, node), StringComparison.Ordinal);
		}
		finally
		{
			await RemoveAsync(session, node);
		}

		// Assert: the writes are audited, and neither a key nor the persist token is recorded.
		Assert.Contains(session.Sinks.AuditEvents, static audit => audit.Access == DeviceOperationAccess.Write && !audit.IsDryRun && audit.Outcome == AuditOutcome.Succeeded);
		AssertHoldsNoSecret(session, [.. node.Secrets, change.PersistToken!]);
	}

	/// <summary>Verifies that the server reverts a confirmed commit that is not confirmed in time; skips unless the run allows the wait.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task ConfirmedCommit_ThatIsNotConfirmed_IsReverted()
	{
		// Arrange
		NetConfLiveNode node = await server.RequireAsync();
		Assert.SkipUnless(
			string.Equals(Environment.GetEnvironmentVariable(REVERT_VARIABLE), "true", StringComparison.OrdinalIgnoreCase),
			$"Set {REVERT_VARIABLE}=true to wait {_revertTimeout.TotalSeconds:0} seconds and more for a confirmed commit to expire.");
		await using Session session = new(node);
		await RequireConfirmedCommitAsync(session, node);
		string text = $"smoke-{Guid.NewGuid():N}";
		NetConfEditRequest change = Describe(text);
		_ = await session.Client.ApplyConfirmedAsync(node.Target, change with { DryRun = true }, _revertTimeout, Token);

		try
		{
			// Act
			_ = await session.Client.ApplyConfirmedAsync(node.Target, change, _revertTimeout, Token);
			Assert.Contains(text, await ReadSmokeAsync(session, node), StringComparison.Ordinal);
			await Task.Delay(_revertTimeout + TimeSpan.FromSeconds(10), Token);

			// Assert
			Assert.DoesNotContain(text, await ReadSmokeAsync(session, node), StringComparison.Ordinal);
		}
		finally
		{
			await RemoveAsync(session, node);
		}
	}

	private static NetConfEditRequest Describe(string text) =>
		new() { ConfigXml = $"<smoke xmlns=\"{Netopeer2Target.SMOKE_NAMESPACE}\"><description>{text}</description></smoke>" };

	private static async Task RequireConfirmedCommitAsync(Session session, NetConfLiveNode node)
	{
		NetConfCapabilities capabilities = await session.Client.GetCapabilitiesAsync(node.Target, Token);
		Assert.True(capabilities.SupportsCandidate && capabilities.SupportsConfirmedCommit, "The server announces no candidate datastore with confirmed commit, so the image or its setup is not as expected.");
	}

	private static async Task<string> ReadSmokeAsync(Session session, NetConfLiveNode node) =>
		(await session.Client.GetConfigAsync(node.Target, NetConfDatastore.Running, _smoke, Token)).Xml ?? string.Empty;

	// The clean-up of a row: a failure of it is reported and does not hide the failure of the row.
	private static async Task RemoveAsync(Session session, NetConfLiveNode node)
	{
		NetConfEditRequest remove = new()
		{
			ConfigXml = $"<smoke xmlns=\"{Netopeer2Target.SMOKE_NAMESPACE}\" xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\" nc:operation=\"remove\"/>",
		};
		try
		{
			_ = await session.Client.ApplyChangeAsync(node.Target, remove, CancellationToken.None);
		}
		catch (NetTillerException ex)
		{
			TestContext.Current.TestOutputHelper?.WriteLine($"The clean-up edit failed: {ex.GetType().Name}");
		}
	}

	private static void AssertHoldsNoSecret(Session session, IReadOnlyList<string> secrets)
	{
		string[] texts =
		[
			.. session.Sinks.AuditEvents.Select(static audit => audit.ToString()),
			.. session.Sinks.TranscriptEntries.Select(static entry => $"{entry.Operation} {entry.Correlation} {entry.Text}"),
			.. session.Sinks.LogEntries.Select(static entry => entry.Text),
		];

		Assert.NotEmpty(secrets);
		Assert.NotEmpty(texts);

		// The index and not the text is reported, so that a failure prints no secret.
		Assert.DoesNotContain(true, texts.Select(text => secrets.Any(secret => text.Contains(secret, StringComparison.Ordinal))));
	}

	/// <summary>A NETCONF client of one test, registered as a host registers it, that pins the certificate of the server and records its audit trail, transcript and log.</summary>
	private sealed class Session : IAsyncDisposable
	{
		private readonly ServiceProvider _provider;

		/// <summary>Initializes a new instance of the <see cref="Session"/> class.</summary>
		/// <param name="node">The started server.</param>
		internal Session(NetConfLiveNode node)
		{
			Sinks = new RecordingSinks();
			ServiceCollection services = new();
			_ = services.AddSingleton(Sinks.Audit);
			_ = services.AddSingleton(Sinks.Transcripts);
			_ = services.AddLogging(logging => logging.AddProvider(Sinks.Logging).SetMinimumLevel(LogLevel.Trace));
			_ = services.AddNetTiller(static options => options.DeviceType = "endpoint_only")
				.UseNetConfProtocol(options =>
				{
					options.Tls.TrustMode = NetConfTrustMode.PinnedOnly;
					options.Tls.ServerCertificatePins.Add(node.ServerPin);
				});
			_provider = services.BuildServiceProvider();
			Client = _provider.GetRequiredService<INetConfClient>();
		}

		/// <summary>Gets the client.</summary>
		/// <value>The client of the registration.</value>
		internal INetConfClient Client { get; }

		/// <summary>Gets what was recorded.</summary>
		/// <value>The sinks of this session.</value>
		internal RecordingSinks Sinks { get; }

		/// <inheritdoc/>
		public async ValueTask DisposeAsync()
		{
			await _provider.DisposeAsync();
			Sinks.Dispose();
		}
	}
}
