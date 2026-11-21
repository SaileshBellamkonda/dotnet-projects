// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>A logging provider that the container creates; the log it writes to is a service of the container.</summary>
/// <param name="log">The shared log.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
internal sealed class AlphaTemplateProvider(ConcurrentQueue<string> log) : LoggingTemplateProvider(LABEL, log)
{
	/// <summary>The text that the provider writes into the log.</summary>
	internal const string LABEL = "alpha";
}
