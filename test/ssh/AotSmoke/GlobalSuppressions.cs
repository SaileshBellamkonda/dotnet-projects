// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

[assembly: SuppressMessage(
	"Reliability",
	"CA2007:Consider calling ConfigureAwait on the awaited task",
	Justification = "The smoke host is a console program: it has no synchronization context.")]
