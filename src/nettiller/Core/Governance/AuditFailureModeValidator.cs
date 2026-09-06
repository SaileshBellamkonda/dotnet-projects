// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Reports a credential domain that fails closed (<see cref="NetTillerOptions.AuditFailureMode"/>) in a container that has no audit sink, when the options of NetTiller are validated, so that a host that validates on start fails to
/// start and every other host fails at the first use of the client.
/// </summary>
/// <remarks>
/// <para>
/// The audit filter exists only when an audit sink is registered, so a domain that fails closed without one would do nothing: every operation would run unaudited, with no signal. The failure is the one of the options of the
/// domain, prefixed with the name of a keyed domain as every other failure is, and its text is fixed.
/// </para>
/// <para>
/// The check asks the container whether an audit sink is registered (<see cref="IServiceProviderIsService"/>) and constructs nothing: a sink may read the options of NetTiller in its constructor, and building the sinks while
/// those options are validated would loop. A container that cannot answer the question is not checked. The validator is registered once, next to <see cref="NetTillerOptionsValidator"/>.
/// </para>
/// </remarks>
/// <param name="services">What the container can tell about its registrations, or <see langword="null"/> when it cannot.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<NetTillerOptions>, so it is not actually unused.")]
internal sealed class AuditFailureModeValidator(IServiceProviderIsService? services = null) : IValidateOptions<NetTillerOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetTillerOptions options)
	{
		if (options is null || options.AuditFailureMode != AuditFailureMode.FailClosed || services is null || services.IsService(typeof(IAuditSink)))
		{
			return ValidateOptionsResult.Success;
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal)
			? string.Empty
			: $"[{name}] ";
		return ValidateOptionsResult.Fail(prefix + "AuditFailureMode is FailClosed, but no audit sink is registered, so no operation could be recorded and none would be refused. Register a sink with the audit sink verb of the governance builder, or set AuditFailureMode to FailOpen.");
	}
}
