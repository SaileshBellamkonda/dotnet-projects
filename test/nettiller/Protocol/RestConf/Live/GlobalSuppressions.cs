// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

[assembly: SuppressMessage(
	"Reliability",
	"CA2007:Consider calling ConfigureAwait on the awaited task",
	Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods and the implicit disposal of an 'await using' declaration cannot be configured.")]

[assembly: SuppressMessage(
	"Naming",
	"CA1707:Identifiers should not contain underscores",
	Justification = "Underscores improve readability in test method names, and constant fields use the repository's UPPER_SNAKE_CASE rule.")]

[assembly: SuppressMessage(
	"Maintainability",
	"CA1515:Consider making public types internal",
	Justification = "xunit runs public test classes only and injects a class fixture into their constructor, which forces the type of the fixture to be public.")]
