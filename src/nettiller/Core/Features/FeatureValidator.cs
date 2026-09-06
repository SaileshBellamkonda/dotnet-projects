// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Fails the validation of the options of NetTiller while the feature log holds a problem, so that a host that validates on start fails to start and every other host fails at the first use of the client.
/// </summary>
/// <remarks>
/// <para>
/// The problems belong to the container, not to a credential domain, so every named and unnamed instance of <see cref="NetTillerOptions"/> reports all of them, as the other validators of the options do; the
/// validators run in the same validation and their failures are listed together. A problem is a finding of the log with the severity <see cref="FeatureSeverity.Problem"/>, whoever wrote it, for example a selection that two builders made on an
/// exclusive seam. Information never fails anything: it is in the catalog and in the report of the health check.
/// </para>
/// <para>
/// The validator is registered for <see cref="NetTillerOptions"/> with the log, and for <see cref="FeatureValidationOptions"/> with the first write to the log; the second is validated on start, so the start of a host fails
/// without the validation of the options of NetTiller being switched on for every host. The failure messages are fixed text: the only variables in them are the seam and the key of the finding, which passed the name
/// grammar, so nothing that came from a device or from a user can appear. The same message is reported once. The validator reads the log when it runs, so a verb that is called after the container was built is seen at
/// the next validation.
/// </para>
/// </remarks>
/// <param name="log">The feature log of the container.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as an IValidateOptions.")]
internal sealed class FeatureValidator(FeatureLog log) : IValidateOptions<NetTillerOptions>, IValidateOptions<FeatureValidationOptions>
{
	/// <summary>Builds the message of a problem.</summary>
	/// <param name="finding">The finding; its seam and key passed <see cref="FeatureNames.IsValidName"/>.</param>
	/// <returns>The fixed text of the finding with the seam and the key inserted.</returns>
	internal static string ProblemMessage(FeatureFinding finding) => $"NetTiller feature problem on the seam '{finding.Seam}' (key '{finding.Key}'): {finding.Text}";

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetTillerOptions options) => Check();

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, FeatureValidationOptions options) => Check();

	private ValidateOptionsResult Check()
	{
		string[] messages = [.. log.OpenProblems.Select(ProblemMessage).Distinct(StringComparer.Ordinal)];
		return messages.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(messages);
	}
}
