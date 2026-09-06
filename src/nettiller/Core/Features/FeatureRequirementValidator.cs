// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Reports the requirements that no feature satisfies when the options of NetTiller are validated, so that a host fails to start while a required feature is missing, and a host that does not run the start-up validation fails at the first use of the client.
/// </summary>
/// <remarks>
/// <para>
/// The requirements belong to the container, not to a credential domain, so every named and unnamed instance of <see cref="NetTillerOptions"/> reports all of them. The validator is registered once, by the first
/// requirement that is stated; it reads the log when it runs, so a feature that is selected after the requirement is seen. The messages are fixed text.
/// </para>
/// </remarks>
/// <param name="log">The feature log of the container.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as an IValidateOptions<NetTillerOptions>.")]
internal sealed class FeatureRequirementValidator(FeatureLog log) : IValidateOptions<NetTillerOptions>
{
	/// <summary>Builds the message of a requirement that no feature satisfies.</summary>
	/// <param name="seam">The id of the seam, which passed <see cref="FeatureNames.IsValidName"/>.</param>
	/// <param name="key">The key of the item, which passed <see cref="FeatureNames.IsValidName"/>.</param>
	/// <returns>The fixed text with the seam and the key inserted.</returns>
	internal static string MissingFeatureMessage(string seam, string key) =>
		$"The NetTiller feature '{key}' of the seam '{seam}' is required and is not registered. Call the verb of the package that supplies it, or remove the package that requires it.";

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetTillerOptions options)
	{
		string[] messages = [.. log.Unmet().Select(static requirement => MissingFeatureMessage(requirement.Seam, requirement.Key)).Distinct(StringComparer.Ordinal)];
		return messages.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(messages);
	}
}
