// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// Decides from a list of rules what a user may do, run, forward and reach. What no rule allows is not allowed.
/// </summary>
/// <remarks>
/// <para>
/// Precedence: all rules that match a request count, in whatever order and however specific they are. A rule that
/// denies wins over every other one, then a rule that requires approval, then a rule that allows. Where none matches,
/// the answer is to abstain, so that the server denies unless another policy allows. A request without the command,
/// subsystem, variable, user or path it is about is denied.
/// </para>
/// <para>
/// Rules that deny or require approval ignore the case of user names; rules that allow do not.
/// </para>
/// <para>
/// Sessions: commands, subsystems and variables are compared character by character with the string the handler gets.
/// No shell reads it, so a rule that denies one command does not deny another spelling of it; allow the commands that
/// are wanted instead. A rule for a shell also grants <c>pty-req</c>, <c>window-change</c>, <c>signal</c> and
/// <c>break</c>; a rule for a command does not. A variable is allowed only by a rule that names it. A <c>session</c>
/// channel, which does nothing by itself, opens for a user some session rule allows something. Nothing else is decided
/// here.
/// </para>
/// <para>
/// Logins: the server refuses a login that no policy allows. Once a rule allows or holds a login, those rules are the
/// list of who may log in, and every other user is denied. Without such a rule, a user may log in when a rule allows or
/// holds something for that user: a shell, a command, a subsystem, a variable, a forwarding or a path. Any other user
/// gets no answer, so that the login fails unless another policy allows it.
/// </para>
/// <para>
/// Forwarding: a network is compared with the resolved address. A request without one is matched by every rule that
/// denies, and by no rule that allows unless the rule names its protocol and no network. To listen, the empty address
/// and <c>localhost</c> stand for the addresses of both families: all of them have to be allowed, and a denial of any
/// denies. A wildcard address is allowed only by a rule without a network or with one of prefix length 0, and is denied
/// by any rule that denies an address it would listen on. Connecting to the unspecified address is denied. Where the
/// client leaves the port to the server, a rule that denies a port matches too.
/// </para>
/// <para>
/// Paths: a folder covers whole names below it. A path that is not absolute and normalized is denied. Deleting, which a
/// rename asks for its source, is denied where a rule denies or holds anything at, below or above the path, since what
/// is moved would leave the reach of the rule. Rules that deny or require approval ignore the case of folder names and
/// their trailing dots and spaces, on every platform, and take a name of the 8.3 short form, such as <c>SECRET~1</c>,
/// to be any name of the rule at its place.
/// </para>
/// <para>
/// An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4251 section 9.4.3; RFC 4254 sections 5, 6 and 7.
/// </para>
/// </remarks>
public sealed class SshAccessPolicy : ISshAuthorizationPolicy, ISshPathPolicy, ISshForwardingPolicy
{
	private readonly SshSessionAccessRules _sessions;
	private readonly SshForwardingAccessRules _forwarding;
	private readonly SshPathAccessRules _paths;

	/// <summary>Initializes a new instance of the <see cref="SshAccessPolicy"/> class.</summary>
	/// <param name="options">The rules; they are copied.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a rule cannot be applied, such as a network that cannot be read or an empty folder.</exception>
	public SshAccessPolicy(SshAccessPolicyOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (SshAccessPolicyValidation.Errors(options) is { Count: > 0 } errors)
		{
			throw new ArgumentException(string.Join(' ', errors), nameof(options));
		}

		_sessions = new SshSessionAccessRules(options.Sessions);
		_forwarding = new SshForwardingAccessRules(options.Forwarding);
		_paths = new SshPathAccessRules(options.Paths);
	}

	/// <summary>Gets whether any rule could let a forwarding through.</summary>
	internal bool GrantsForwarding => _forwarding.Grants;

	/// <inheritdoc/>
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		SshAuthorizationDecision decision = _sessions.Decide(request);

		// The server needs an answer that allows a login; without a list of who may log in, any grant is one.
		if (decision == SshAuthorizationDecision.Abstain
			&& request is { Kind: SshAuthorizationKind.Login, User.UserName: { } user }
			&& (_sessions.Grants(user) || _forwarding.GrantsTo(user) || _paths.GrantsTo(user)))
		{
			decision = SshAuthorizationDecision.Allow;
		}

		return ValueTask.FromResult(decision);
	}

	/// <inheritdoc/>
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return ValueTask.FromResult(_paths.Decide(request));
	}

	/// <inheritdoc/>
	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		return ValueTask.FromResult(_forwarding.Decide(context));
	}
}
