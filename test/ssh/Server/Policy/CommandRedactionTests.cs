// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>The command line as it is stored once the host masks it; the handler and the policy get the real one.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandRedactionTests : IDisposable
{
	private const string SECRET = "s3cr3t-value";
	private const string COMMAND = "login --password " + SECRET;
	private const string MASKED = "login --password ***";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public CommandRedactionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData("none", COMMAND)]
	[InlineData("masks", MASKED)]
	[InlineData("throws", "[command not recorded]")]
	[InlineData("answers nothing", "[command not recorded]")]
	[Trait("Case", "TC-AUDIT-041")]
	public async Task CommandIsStoredAsTheRedactorGivesIt(string redactor, string stored)
	{
		RecordingPolicy policy = new();
		await using PolicyServer server = await PolicyServer.StartAsync(Token, builder =>
		{
			builder.AddAuthorizationPolicy(PolicyServer.OWNER, "spy", policy);
			Use(builder, redactor);
		});
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.True((await peer.SessionAsync(SshSessionRequests.Command(COMMAND), Token)).Accepted);

		await Waiting.UntilAsync(() => server.Audit.Events.Any(static record => record.Type == SshAuditEventTypes.COMMAND), Token);
		Assert.Equal(stored, server.Audit.Events.Single(static record => record.Type == SshAuditEventTypes.COMMAND).Target);
		Assert.Equal([COMMAND], server.Commands.Started);
		Assert.Equal(COMMAND, policy.Commands.Single());

		if (redactor != "none")
		{
			AssertNoSecret(server);
		}
	}

	// A denied command and a held one are stored too, by the policy decision and the approval.
	[Theory]
	[InlineData(SshAuthorizationDecision.Deny)]
	[InlineData(SshAuthorizationDecision.RequireApproval)]
	[Trait("Case", "TC-AUDIT-041")]
	public async Task DecisionsAboutACommand_AreStoredRedacted(SshAuthorizationDecision decision)
	{
		await using PolicyServer server = await PolicyServer.StartAsync(Token, builder =>
		{
			builder.AddAuthorizationPolicy(PolicyServer.OWNER, "spy", new RecordingPolicy { Command = decision });
			Use(builder, "masks");
		});
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		// Held with no approver, the request is refused and the decision recorded.
		Assert.False((await peer.SessionAsync(SshSessionRequests.Command(COMMAND), Token)).Accepted);

		await Waiting.UntilAsync(() => server.Audit.Events.Any(static record => record.Target == MASKED), Token);
		AssertNoSecret(server);
	}

	private static void Use(ISshServerBuilder builder, string redactor)
	{
		if (redactor != "none")
		{
			builder.UseCommandRedactor(PolicyServer.OWNER, new Redactor(redactor));
		}
	}

	private static void AssertNoSecret(PolicyServer server) =>
		Assert.DoesNotContain(
			server.Audit.Events,
			static record => record.Target?.Contains(SECRET, StringComparison.Ordinal) == true
				|| record.Properties.Values.Any(static value => value.Contains(SECRET, StringComparison.Ordinal)));

	private sealed class Redactor(string behaviour) : ISshCommandRedactor
	{
		public string Redact(string command) => behaviour switch
		{
			"masks" => command.Replace(SECRET, "***", StringComparison.Ordinal),
			"throws" => throw new InvalidOperationException("The redactor fails on " + command),
			_ => null!,
		};
	}

	private sealed class RecordingPolicy : ISshAuthorizationPolicy
	{
		public ConcurrentQueue<string?> Commands { get; } = new();

		public SshAuthorizationDecision Command { get; init; } = SshAuthorizationDecision.Allow;

		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
		{
			if (request.RequestName != SshSessionRequestNames.EXEC)
			{
				return ValueTask.FromResult(SshAuthorizationDecision.Allow);
			}

			Commands.Enqueue(request.Target);

			return ValueTask.FromResult(Command);
		}
	}
}
