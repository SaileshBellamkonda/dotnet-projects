// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Refuses link settings that would give no working link, so that a host with one does not start.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusAcknowledgeLinkOptionsValidator : IValidateOptions<OpsRotaPlusAcknowledgeLinkOptions>
{
	private const int MAX_ADDRESS_LENGTH = 200;

	// The longest link and a little of the message.
	private const int MIN_SMS_LENGTH = 320;

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, OpsRotaPlusAcknowledgeLinkOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		List<string> failures = [];

		Require(
			options.PublicBaseAddress is { IsAbsoluteUri: true } address
				&& address.Scheme == Uri.UriSchemeHttps
				&& address.Query.Length == 0
				&& address.Fragment.Length == 0
				&& address.AbsoluteUri.Length <= MAX_ADDRESS_LENGTH,
			$"PublicBaseAddress must be an https address of at most {MAX_ADDRESS_LENGTH} characters, without a query or a fragment.");
		Require(options.AcknowledgeLinkChannels.All(Enum.IsDefined), "AcknowledgeLinkChannels holds a value that is not a channel.");
		Require(!options.AcknowledgeLinkChannels.Contains(NotificationType.PhoneCall), "A voice call cannot carry a link.");
		Require(
			options.MaxSmsBodyLength is >= MIN_SMS_LENGTH and <= AlertMessage.MaxBodyLength,
			$"MaxSmsBodyLength must be from {MIN_SMS_LENGTH} to {AlertMessage.MaxBodyLength}.");

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);

		void Require(bool holds, string failure)
		{
			if (!holds)
			{
				failures.Add(failure);
			}
		}
	}
}
