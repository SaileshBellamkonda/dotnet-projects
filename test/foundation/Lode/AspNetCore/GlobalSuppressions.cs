// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

[assembly: SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Tests run on the test runner's context.")]
[assembly: SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "MVC finds public controllers only, and their models are public with them.")]
[assembly: SuppressMessage("Naming", "CA1724:Type names should not match namespaces", Justification = "The names are those of the sample in the guide.")]
[assembly: SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The application owns what the tests hand to it.")]
