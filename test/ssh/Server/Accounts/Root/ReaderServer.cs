// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>The services of a server with accounts, whose readers are processes of the separation host.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
internal sealed class ReaderServer : ISshAuditRecorder, IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	public ReaderServer(Action<SshOperatingSystemAccountOptions>? configure = null, bool readerHasAccounts = true, bool refusesRootServices = false)
	{
		ServiceCollection services = new();
		services.AddSingleton<ISshAuditRecorder>(this);
		_ = services.AddSshServer().UseOperatingSystemAccounts("test", options =>
		{
			options.ServiceAccount = "goldbull-reader";
			configure?.Invoke(options);
		});
		string host = Path.Combine(AppContext.BaseDirectory, "GoldBull.Ssh.SeparationHost");
		_ = services.Configure<SshServerSeparationOptions>(options =>
			options.Command = new SshNetworkCommand(host, [])
			{
				Suffix = [.. readerHasAccounts ? ["--accounts"] : Array.Empty<string>(), .. refusesRootServices ? ["--unprivileged"] : Array.Empty<string>()],
			});
		_provider = services.BuildServiceProvider();
	}

	public List<SshAuditEvent> Events { get; } = [];

	public ISshAuthorizedKeyStore Store => _provider.GetRequiredService<ISshAuthorizedKeyStore>();

	public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		lock (Events)
		{
			Events.Add(auditEvent);
		}

		return new ValueTask<bool>(true);
	}

	public async Task<IReadOnlyList<byte[]>> FindAsync(string user) =>
		[.. (await Store.FindAsync(user, TestContext.Current.CancellationToken)).Select(static key => key.Key.Blob.ToArray())];

	/// <summary>Asserts that no key is used and that the reason, which holds the words, is in the audit trail.</summary>
	public async Task RefusesAsync(string user, string words)
	{
		SshKeyException refused = await Assert.ThrowsAsync<SshKeyException>(() => FindAsync(user));

		Assert.Contains(words, refused.Message, StringComparison.Ordinal);
		SshAuditEvent recorded = Events[^1];
		Assert.Equal((SshAuditEventTypes.AUTHORIZED_KEY, SshAuditOutcome.Failure, user), (recorded.Type, recorded.Outcome, recorded.UserName));
		Assert.Equal(refused.Message, recorded.Properties["reason"]);
	}

	public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
