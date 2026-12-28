// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;

using MimeKit;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Starts one GreenMail container, an IMAP server with authentication turned on, for the tests of a class.</summary>
/// <remarks>Without a Docker engine nothing starts and every test that asks for the server skips; with one, a failure to start fails the tests.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class GreenMailFixture : IAsyncLifetime
{
	// GreenMail is under the Apache License 2.0
	private const string IMAGE = "greenmail/standalone:2.1.19";
	private const int IMAP = 3143;
	private const int IMAPS = 3993;

	internal const string USER = "alice";
	internal const string PASSWORD = "zq9-mailbox-secret";

	private IContainer? _container;
	private string? _skipReason;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		// The options of the image turn authentication off, so they are replaced. Without a keystore option GreenMail serves TLS
		// with the self-signed certificate it ships with
		_container = new ContainerBuilder(IMAGE)
			.WithEnvironment("GREENMAIL_OPTS", string.Join(
				' ',
				"-Dgreenmail.setup.test.imap",
				"-Dgreenmail.setup.test.imaps",
				"-Dgreenmail.hostname=0.0.0.0",
				$"-Dgreenmail.users={USER}:{PASSWORD}@example.test"))
			.WithPortBinding(IMAP, assignRandomHostPort: true)
			.WithPortBinding(IMAPS, assignRandomHostPort: true)
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Starting GreenMail API server"))
			.Build();
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(5));
		await _container.StartAsync(limit.Token).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Gets the port of IMAP without TLS, or skips the calling test when no Docker engine answers.</summary>
	internal int RequirePort(bool tls = false)
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return _container!.GetMappedPublicPort(tls ? IMAPS : IMAP);
	}

	/// <summary>Creates a folder of its own for a test and puts the messages in it, in order.</summary>
	internal async Task<(string Folder, uint UidValidity, IReadOnlyList<uint> Uids)> CreateFolderAsync(
		CancellationToken cancellationToken, params MimeMessage[] messages)
	{
		using ImapClient client = await OpenAsync(cancellationToken).ConfigureAwait(false);
		IMailFolder root = client.GetFolder(client.PersonalNamespaces[0]);
		IMailFolder folder = await root.CreateAsync($"test-{Guid.NewGuid():N}", isMessageFolder: true, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException("The folder was not created.");
		List<uint> uids = [];
		foreach (MimeMessage message in messages)
		{
			MailKit.UniqueId? uid = await folder.AppendAsync(new AppendRequest(message), cancellationToken).ConfigureAwait(false);
			uids.Add(uid!.Value.Id);
		}

		_ = await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken).ConfigureAwait(false);
		uint uidValidity = folder.UidValidity;
		await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
		return (folder.FullName, uidValidity, uids);
	}

	private async Task<ImapClient> OpenAsync(CancellationToken cancellationToken)
	{
		ImapClient client = new();
		await client.ConnectAsync("127.0.0.1", RequirePort(), SecureSocketOptions.None, cancellationToken).ConfigureAwait(false);
		await client.AuthenticateAsync(USER, PASSWORD, cancellationToken).ConfigureAwait(false);
		return client;
	}
}
