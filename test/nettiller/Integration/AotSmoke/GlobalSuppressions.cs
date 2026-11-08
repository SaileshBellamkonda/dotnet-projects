// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

[assembly: SuppressMessage(
	"Reliability",
	"CA2007:Consider calling ConfigureAwait on the awaited task",
	Justification = "The smoke host is a console program: it has no synchronization context, and its awaits are the sequence of its steps.")]
[assembly: SuppressMessage(
	"Performance",
	"CA1812:Avoid uninstantiated internal classes",
	Justification = "The classes of the host that the container, a listener or a registry creates (the logger, the filter, the providers and the parsers) are instantiated by the libraries.")]
[assembly: SuppressMessage(
	"Globalization",
	"CA1303:Do not pass literals as localized parameters",
	Justification = "The smoke host prints machine-compared diagnostics, which are never shown to a user and are not localized.")]
