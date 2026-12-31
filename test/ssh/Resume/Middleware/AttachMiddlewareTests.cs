// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Security.Cryptography;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Resume.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Middleware;

namespace GoldBull.Ssh.Resume.Middleware;

/// <summary>The middleware of an attach to a held session.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AttachMiddlewareTests : ResumeTestBase
{
	private const string NAME = "guard";

	[Fact]
	[Trait("Case", "TC-MWREQ-028")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer disposes its key.")]
	public async Task AnAttach_AsksEachMiddlewareOnce_WithTheHeldSession()
	{
		Guard<SshResumeMiddlewareContext> resumes = new();
		Guard<SshRequestMiddlewareContext> requests = new();
		ResumeServer server = await StartServerAsync(new ServerSettings
		{
			Server = builder => builder
				.AddMiddleware(ResumeServer.OWNER, NAME, resumes)
				.AddMiddleware(ResumeServer.OWNER, "requests", requests),
		});
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		server.KeyOptions = [new SshAuthorizedKeyOption("command-override", "report", IsCritical: true)];
		SshConnectionIdentity identity = Identity(new SshPublicKeyAuthenticationMethod(key));
		byte[] secret = await HoldAsync(server, await ConnectRawAsync(identity), Token);
		requests.Seen.Clear();
		resumes.Seen.Clear();

		_ = await AttachRawAsync(await ConnectRawAsync(identity), secret);

		SshResumeMiddlewareContext asked = Assert.Single(resumes.Seen);
		Assert.Equal("shell", asked.Session.RequestName);
		Assert.Equal("report", asked.Session.Command);
		// The attach is a request, so the one over the request context sees it too, and nothing else of it.
		_ = Assert.Single(requests.Seen, static seen => seen is SshResumeMiddlewareContext);
		_ = Assert.Single(requests.Seen, static seen => seen is not SshLoginMiddlewareContext);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-029")]
	public async Task ARefusedAttach_KeepsTheSession()
	{
		Guard<SshResumeMiddlewareContext> resumes = new();
		ResumeServer server = await StartServerAsync(new ServerSettings { Server = builder => builder.AddMiddleware(ResumeServer.OWNER, NAME, resumes) });
		byte[] secret = await HoldAsync(server, await ConnectRawAsync(), Token);
		TaskCompletionSource hanging = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Func<CancellationToken, ValueTask>[] failures =
		[
			static _ => ValueTask.CompletedTask,
			static _ => throw new InvalidOperationException("Broken."),
			async token =>
			{
				hanging.SetResult();
				await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
			},
		];

		foreach (Func<CancellationToken, ValueTask> failure in failures)
		{
			resumes.Instead = failure;
			ISshConnection attaching = await ConnectRawAsync();
			Task<SshChannelOpenException> refused = RefusedAsync(attaching, secret);

			if (failure == failures[2])
			{
				await hanging.Task.WaitAsync(Token);
				Time.Advance(TimeSpan.FromSeconds(30));
			}

			Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, (await refused).FailureReason);
			await server.UntilHeldAsync(1, Token);
		}

		resumes.Instead = null;
		_ = await AttachRawAsync(await ConnectRawAsync(), secret);

		Assert.Equal(3, server.Events.Count(static written => written.Type == SshAuditEventTypes.POLICY_DECISION && written.Outcome == SshAuditOutcome.Denied
			&& written.Properties.TryGetValue("middleware", out string? middleware) && middleware == ResumeServer.OWNER + "/" + NAME));
		Assert.Equal(3, server.Events.Count(static written => written.Type == "session-attach-refused"));
	}

	private async Task<byte[]> HoldAsync(ResumeServer server, ISshConnection connection, CancellationToken cancellationToken = default)
	{
		(ISshChannel _, byte[] secret) = await StartRawAsync(connection);
		Network.CutLast();
		await server.UntilHeldAsync(1, cancellationToken);

		return secret;
	}

	private sealed class Guard<TContext> : ISshServerMiddleware<TContext>
		where TContext : SshServerContext
	{
		public ConcurrentQueue<TContext> Seen { get; } = new();

		/// <summary>Gets or sets what is done in place of passing the request on.</summary>
		public Func<CancellationToken, ValueTask>? Instead { get; set; }

		public ValueTask InvokeAsync(TContext context, SshMiddlewareNext<TContext> next, CancellationToken cancellationToken = default)
		{
			Seen.Enqueue(context);

			return Instead is null ? next(context, cancellationToken) : Instead(cancellationToken);
		}
	}
}
