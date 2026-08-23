// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Represents an optional, per-request override of the SSH connection target.
/// </summary>
/// <param name="Host">The hostname or IP address to connect to, overriding the configured host. <see langword="null"/> to use the configured host.</param>
/// <param name="Port">The TCP port to connect to, overriding the configured port. <see langword="null"/> to use the configured port.</param>
/// <remarks>
/// <para>
/// This type deliberately carries only <see cref="Host"/> and <see cref="Port"/>. The account an SSH session
/// authenticates as, and every credential used to authenticate it, come exclusively from the worker's configured
/// options and are never accepted from an orchestration request — so a request can redirect where a command runs,
/// but never who it runs as, and no credential can ever be written into the DTFx orchestration history.
/// </para>
/// <para>
/// Whether an override is honored at all is itself a configuration decision; see
/// <see cref="SshOptions.AllowRequestConnectionOverride"/>.
/// </para>
/// </remarks>
public record SshConnectionOverrideV1(string? Host = null, int? Port = null);
