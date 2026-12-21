// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Governance;

namespace GoldBull.NetTiller.Protocol.RestConf.Live;

/// <summary>The smoke rows of the RESTCONF client against one target, over pinned TLS and through the public API. The write row creates one harmless node of a throwaway lab and deletes it again.</summary>
/// <typeparam name="TTarget">The target.</typeparam>
/// <param name="target">The started target of the class.</param>
public abstract class RestConfLiveTests<TTarget>(TTarget target) : IClassFixture<TTarget>
	where TTarget : RestConfLiveTarget
{
	private const string PUT = "restconf.put";

	private const string DELETE = "restconf.delete";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Verifies that the probe connects and authenticates over the pinned TLS connection.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task Probe_OverThePinnedConnection_Connects()
	{
		// Arrange
		RestConfLiveNode node = await target.RequireAsync();
		await using RestConfLiveSession session = new(node);

		// Act
		DeviceProbeResult probe = await session.Client.ProbeAsync(node.Target, Token);

		// Assert
		Assert.True(probe.Connected, $"{probe.ErrorKind}: {probe.Error}");
	}

	/// <summary>Verifies that the root of the server is found and that its YANG library is read.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task Capabilities_HaveTheRootAndTheModulesOfTheYangLibrary()
	{
		// Arrange
		RestConfLiveNode node = await target.RequireAsync();
		await using RestConfLiveSession session = new(node);

		// Act
		await using DeviceEndpointLease lease = await session.Client.OpenAsync(node.Target, Token);
		RestConfCapabilities capabilities = await session.Client.GetCapabilitiesAsync(node.Target, Token);

		// Assert
		Assert.Equal("/restconf", lease.Info.Attributes["restconf-root"]);
		Assert.Contains(capabilities.Modules, module => module.Name == target.Model.ModuleName);
		Assert.False(capabilities.Truncated);
	}

	/// <summary>Verifies that a small configuration subtree is read.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task Get_ReadsAConfigurationSubtree()
	{
		// Arrange
		RestConfLiveNode node = await target.RequireAsync();
		await using RestConfLiveSession session = new(node);

		// Act
		RestConfResponse response = await session.Client.GetAsync(node.Target, new() { Path = target.Model.ReadPath }, Token);

		// Assert
		Assert.True(response.Found);
		Assert.Equal(200, response.StatusCode);
		Assert.Contains(target.Model.ReadContains, response.Payload?.Content, StringComparison.Ordinal);
	}

	/// <summary>Verifies the write cycle: a dry run that sends nothing, then PUT, GET and DELETE, each in the audit trail, with no secret in the audit, the transcript or the log.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task Write_IsPlannedThenSentReadAndDeleted_AndAuditedWithoutASecret()
	{
		// Arrange
		RestConfLiveModel model = target.Model;
		RestConfLiveNode node = await target.RequireAsync();
		await using RestConfLiveSession session = new(node);
		RestConfRequest resource = new() { Path = model.WritePath };
		RestConfRequest write = resource with { Body = new() { Encoding = RestConfEncoding.Json, Content = model.WriteBody } };
		Assert.False((await session.Client.GetAsync(node.Target, resource, Token)).Found);

		// Act and assert: the dry run plans and sends nothing.
		RestConfResponse plan = await session.Client.PutAsync(node.Target, write with { DryRun = true }, Token);

		Assert.Equal(0, plan.StatusCode);
		Assert.Contains(model.WritePath, plan.PlannedText, StringComparison.Ordinal);
		Assert.False((await session.Client.GetAsync(node.Target, resource, Token)).Found);

		bool deleted = false;
		try
		{
			RestConfResponse put = await session.Client.PutAsync(node.Target, write, Token);
			Assert.InRange(put.StatusCode, 201, 204);

			RestConfResponse written = await session.Client.GetAsync(node.Target, resource, Token);
			Assert.True(written.Found);
			Assert.Contains(model.WrittenContains, written.Payload?.Content, StringComparison.Ordinal);

			RestConfResponse removed = await session.Client.DeleteAsync(node.Target, resource, Token);
			deleted = true;
			Assert.Equal(204, removed.StatusCode);
			Assert.False((await session.Client.GetAsync(node.Target, resource, Token)).Found);
		}
		finally
		{
			if (!deleted)
			{
				await RemoveAsync(session, node, resource);
			}
		}

		// Assert: the audit holds the dry run and the two writes.
		AuditEvent[] writes = [.. session.Sinks.AuditEvents.Where(static audit => audit.Access == DeviceOperationAccess.Write)];
		Assert.Equal([PUT, PUT, DELETE], writes.Select(static audit => audit.OperationName));
		Assert.Equal([true, false, false], writes.Select(static audit => audit.IsDryRun));
		Assert.All(writes, static audit => Assert.Equal(AuditOutcome.Succeeded, audit.Outcome));

		// The transcript holds what was sent: one PUT and one DELETE, and nothing of the dry run.
		string?[] sent = [.. session.Sinks.TranscriptEntries.Where(static entry => entry.Direction == TranscriptDirection.Write).Select(static entry => entry.Operation)];
		Assert.Equal(1, sent.Count(static operation => operation == PUT));
		Assert.Equal(1, sent.Count(static operation => operation == DELETE));
		AssertHoldsNoSecret(session, node);
	}

	/// <summary>Verifies that a server that advertises YANG Patch applies an edit and removes it again; skips when the server does not advertise it.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task YangPatch_IsAppliedWhereTheServerAdvertisesIt()
	{
		// Arrange
		RestConfLiveModel model = target.Model;
		RestConfLiveNode node = await target.RequireAsync();
		await using RestConfLiveSession session = new(node);
		RestConfCapabilities capabilities = await session.Client.GetCapabilitiesAsync(node.Target, Token);
		Assert.SkipUnless(capabilities.SupportsYangPatch, "The server does not advertise the YANG Patch capability (RFC 8072), so no YANG Patch is sent to it.");
		RestConfRequest resource = new() { Path = model.WritePath };
		RestConfRequest patch = new()
		{
			Path = model.PatchPath,
			PatchId = "smoke",
			Edits = [new() { EditId = "1", Operation = RestConfEditOperation.Replace, Target = model.PatchTarget, Value = new() { Encoding = RestConfEncoding.Json, Content = model.WriteBody } }],
		};

		// Act and assert
		try
		{
			RestConfResponse applied = await session.Client.PatchEditsAsync(node.Target, patch, Token);
			Assert.InRange(applied.StatusCode, 200, 204);
			Assert.True((await session.Client.GetAsync(node.Target, resource, Token)).Found);
		}
		finally
		{
			await RemoveAsync(session, node, resource);
		}
	}

	// The clean-up of a failed row: a node that is not there is not an error of the clean-up.
	private static async Task RemoveAsync(RestConfLiveSession session, RestConfLiveNode node, RestConfRequest resource)
	{
		try
		{
			_ = await session.Client.DeleteAsync(node.Target, resource, CancellationToken.None);
		}
		catch (NetTillerException ex)
		{
			TestContext.Current.TestOutputHelper?.WriteLine($"The clean-up delete failed: {ex.GetType().Name}");
		}
	}

	private static void AssertHoldsNoSecret(RestConfLiveSession session, RestConfLiveNode node)
	{
		string[] texts =
		[
			.. session.Sinks.AuditEvents.Select(static audit => audit.ToString()),
			.. session.Sinks.TranscriptEntries.Select(static entry => $"{entry.Operation} {entry.Correlation} {entry.Text}"),
			.. session.Sinks.LogEntries.Select(static entry => entry.Text),
		];

		Assert.NotEmpty(node.Secrets);
		Assert.NotEmpty(texts);

		// The index and not the text is reported, so that a failure prints no secret.
		Assert.DoesNotContain(true, texts.Select(text => node.Secrets.Any(secret => text.Contains(secret, StringComparison.Ordinal))));
	}
}

/// <summary>The smoke rows against the Clixon example server, a container of its own that Testcontainers starts. CI excludes it with <c>Category=Docker</c>.</summary>
/// <param name="target">The started server.</param>
[Trait("Category", "Docker")]
[Trait("Lab", "Clixon")]
public sealed class ClixonRestConfLiveTests(ClixonRestConfTarget target) : RestConfLiveTests<ClixonRestConfTarget>(target)
{
	private readonly ClixonRestConfTarget _target = target;

	/// <summary>Verifies that the root is found and a configuration subtree read over HTTP/2, which the client asks for with <see cref="RestConfOptions.AllowHttp2"/>.</summary>
	/// <returns>A task that completes when the test is done.</returns>
	[Fact]
	public async Task Get_OverHttp2_ReadsAConfigurationSubtree()
	{
		// Arrange
		RestConfLiveNode node = await _target.RequireAsync();
		await using RestConfLiveSession session = new(node, allowHttp2: true);

		// Act
		RestConfResponse response = await session.Client.GetAsync(node.Target, new() { Path = _target.Model.ReadPath }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Contains(_target.Model.ReadContains, response.Payload?.Content, StringComparison.Ordinal);
	}
}

/// <summary>The smoke rows against an Arista cEOS node: a class of the opt-in Gated tier, whose image comes from a vendor account. CI never selects it.</summary>
/// <param name="target">The started node.</param>
[Trait("Category", "Docker")]
[Trait("Category", "ContainerLab")]
[Trait("Lab", "Gated")]
public sealed class CeosRestConfLiveTests(CeosRestConfTarget target) : RestConfLiveTests<CeosRestConfTarget>(target);
