// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authorization;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// One of the two subsystems on a server with operating system accounts: the monitor carries out the requests for the
/// user of its own login record. The key store writes as the account; certificate stores stay in the monitor.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 4819 sections 3 to 5; RFC 7076 sections 3 to 6.</para>
/// </remarks>
internal sealed class SshPublicKeyAccountService(IServiceProvider services, string? builderName, string subsystemName, int version, SshPublicKeyGates gates)
	: ISshAccountService
{
	public string SubsystemName => subsystemName;

	public bool UsesAccountProcess => false;

	// The network process needs nothing but the subsystem, and the server's process what its settings name.
	public string? FindProblem(IServiceProvider provider) => null;

	public ISshAccountServiceSession OpenForMonitor(SshAccountServiceContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		return new Enforcing(this, context);
	}

	public ISshAccountServiceSession OpenForAccount(SshAuthenticatedUser user) =>
		throw new NotSupportedException("The public key subsystem does no work in the process of an account.");

	private async ValueTask<ReadOnlyMemory<byte>> HandleAsync(
		SshAccountServiceContext context,
		ReadOnlyMemory<byte> request,
		CancellationToken cancellationToken)
	{
		SshPublicKeySubsystemOptions options = services.GetRequiredService<IOptionsMonitor<SshPublicKeySubsystemOptions>>()
			.Get(builderName ?? Options.DefaultName);
		SshPublicKeyCall call = SshPublicKeyMessages.ReadCall(request.Span, options.MaximumAttributesPerRequest);
		ISshAuthorizedKeyStore? keys = SshPublicKeySubsystem.KeyStore(services, builderName, options);

		// The version the network process names is no more than the one of the subsystem it may ask for.
		SshPublicKeyAnswer answer = keys is null || call.Version < 2 || call.Version > version
			? new SshPublicKeyAnswer(SshPublicKeyStatus.GeneralFailure, [])
			: await new SshPublicKeyOperations(
				context.User.UserName,
				options,
				keys,
				builderName is null ? services.GetRequiredService<ISshRegistry>() : services.GetRequiredKeyedService<ISshRegistry>(builderName),
				gates,
				services.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.PublicKeys"),
				context.Audit).AnswerAsync(call, cancellationToken).ConfigureAwait(false);
		ReadOnlyMemory<byte> reply = SshPublicKeyMessages.Write(answer);

		// What does not fit is not cut short.
		return reply.Length <= SshAccountServiceLimits.MAXIMUM_REPLY
			? reply
			: SshPublicKeyMessages.Write(new SshPublicKeyAnswer(SshPublicKeyStatus.GeneralFailure, []));
	}

	private sealed class Enforcing(SshPublicKeyAccountService service, SshAccountServiceContext context) : ISshAccountServiceSession
	{
		public ValueTask<ReadOnlyMemory<byte>> HandleAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default) =>
			service.HandleAsync(context, request, cancellationToken);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
