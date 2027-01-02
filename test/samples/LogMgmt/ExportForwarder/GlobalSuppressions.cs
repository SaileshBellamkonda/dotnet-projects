// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

[assembly: SuppressMessage(
	"Reliability",
	"CA2007:Consider calling ConfigureAwait on the awaited task",
	Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
