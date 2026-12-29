// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>
/// Marks a registration that does nothing with the identity of the server: it works only through the
/// <see cref="ISshUserSession"/> it is given, or the server has it run in the process of the account.
/// </summary>
/// <remarks>
/// <para>
/// A handler, subsystem, file system provider or forwarding connector or listener without it is taken to act with the
/// server's own identity, so that a server which runs work as the user can tell it apart when it starts.
/// </para>
/// <para>
/// A forwarding connector or listener factory with it is run in the process of the account, with the target or the
/// address the server's policies judged.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1040:Avoid empty interfaces", Justification = "A marker a server looks for on a registration at start.")]
public interface ISshUserScoped;
