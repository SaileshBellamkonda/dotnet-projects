// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Interop.OpenSsh;

/// <summary>The tests that share one OpenSSH server.</summary>
[CollectionDefinition(nameof(OpenSshServerCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit requires a public collection definition.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name says what xUnit calls it.")]
public sealed class OpenSshServerCollection : ICollectionFixture<OpenSshServerFixture>;
