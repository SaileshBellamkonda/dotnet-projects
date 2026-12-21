// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>
/// The sample's rule for writes over RESTCONF: a delete is always refused, and any other write must match one of <c>Sample:RestConf:AllowedWritePrefixes</c>.
/// </summary>
/// <remarks>
/// The gate reads the intent text of the write, <c>restconf &lt;verb&gt; &lt;target&gt;</c>, which holds no query and no value of a body. It is asked once, before a connection
/// is opened, so a refusal means that nothing was sent. This is demo policy, not a security boundary.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by dependency injection.")]
internal sealed class RestConfWriteGate(IOptionsMonitor<SampleOptions> options) : ISessionWriteGate
{
	/// <summary>The start of the intent text of every RESTCONF operation.</summary>
	public const string INTENT_PREFIX = "restconf ";

	private const string DENIED = "sample.restconf.write-refused";

	/// <inheritdoc/>
	public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		IEnumerable<string> allowed = options.CurrentValue.RestConf.AllowedWritePrefixes;
		bool refused = request.Writes.Any(write => write.Text.StartsWith(INTENT_PREFIX, StringComparison.Ordinal)
			&& (write.Text.StartsWith($"{INTENT_PREFIX}delete ", StringComparison.Ordinal) || !allowed.Any(prefix => write.Text.StartsWith(prefix, StringComparison.Ordinal))));

		return ValueTask.FromResult(refused ? CommandPolicyDecision.Deny(DENIED) : CommandPolicyDecision.Allow());
	}
}
