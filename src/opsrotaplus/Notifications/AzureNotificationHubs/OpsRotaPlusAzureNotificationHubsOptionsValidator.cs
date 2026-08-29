// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Validates <see cref="OpsRotaPlusAzureNotificationHubsOptions"/> against the data annotations declared on its properties.
/// </summary>
/// <remarks>
/// <para>
/// The validation code is generated at compile time by the options validation source generator, so it needs no
/// reflection and stays trim- and AOT-safe. A failure names the property and never carries its value, so a
/// credential never reaches a log through a validation message.
/// </para>
/// </remarks>
[OptionsValidator]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<OpsRotaPlusAzureNotificationHubsOptions>, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusAzureNotificationHubsOptionsValidator : IValidateOptions<OpsRotaPlusAzureNotificationHubsOptions>
{
}
