// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

internal sealed partial class NetTillerWorkerHost
{
	/// <summary>
	/// Copies every property of one set of Core options onto another: the scalars one by one and the patterns of <see cref="NetTillerOptions.SecretLinePatterns"/> as a new list and the entries of <see cref="NetTillerOptions.EnterSequences"/> as a new map. The copy is typed, a line per
	/// property: the field-by-field copy it replaced silently dropped <c>DeviceType</c>, <c>PrivateKey</c> and <c>MaxConcurrentSessionsPerDevice</c>, and the reflection copy after it was a reflection use in a
	/// fixture of a library that is built to be AOT-clean. A property added to <see cref="NetTillerOptions"/> later is not copied until a line for it is added here; <c>NetTillerWorkerHostTests</c> fails until it is.
	/// The SSH settings are copied by <see cref="CopySshOptions"/>.
	/// </summary>
	/// <param name="source">The options to copy from.</param>
	/// <param name="target">The options to copy onto (typically the fresh instance <c>AddNetTiller</c> hands to its configure callback).</param>
	public static void CopyOptions(NetTillerOptions source, NetTillerOptions target)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(target);

		target.Host = source.Host;
		target.Port = source.Port;
		target.DeviceType = source.DeviceType;
		target.EnterSequence = source.EnterSequence;
		target.Username = source.Username;
		target.Password = source.Password;
		target.PrivilegedModeSecret = source.PrivilegedModeSecret;
		target.PrivateKey = source.PrivateKey;
		target.PrivateKeyPath = source.PrivateKeyPath;
		target.PrivateKeyPassphrase = source.PrivateKeyPassphrase;
		target.ConnectionTimeout = source.ConnectionTimeout;
		target.ReadTimeout = source.ReadTimeout;
		target.ConfigReadTimeout = source.ConfigReadTimeout;
		target.MaxBufferedOutputLength = source.MaxBufferedOutputLength;
		target.MaxConcurrentSessionsPerDevice = source.MaxConcurrentSessionsPerDevice;
		target.SessionAcquireTimeout = source.SessionAcquireTimeout;
		target.SessionCloseTimeout = source.SessionCloseTimeout;
		target.ApprovalTimeout = source.ApprovalTimeout;
		target.GovernanceCallTimeout = source.GovernanceCallTimeout;
		target.AuditFailureMode = source.AuditFailureMode;
		target.FileTransferRoot = source.FileTransferRoot;
		target.FileTransferTimeout = source.FileTransferTimeout;
		target.FileTransferStartTimeout = source.FileTransferStartTimeout;
		target.RedactConfigSecrets = source.RedactConfigSecrets;
		target.RedactCommandOutput = source.RedactCommandOutput;
		target.SessionLogDirectory = source.SessionLogDirectory;
		target.SessionPoolEnabled = source.SessionPoolEnabled;
		target.SessionPoolMaxIdleSessions = source.SessionPoolMaxIdleSessions;
		target.SessionPoolIdleTimeout = source.SessionPoolIdleTimeout;
		target.SessionPoolMaxLifetime = source.SessionPoolMaxLifetime;
		target.SecretLinePatterns.Clear();
		target.SecretLinePatterns.AddRange(source.SecretLinePatterns);
		target.EnterSequences.Clear();
		foreach (KeyValuePair<string, string> sequence in source.EnterSequences)
		{
			target.EnterSequences[sequence.Key] = sequence.Value;
		}
	}

	/// <summary>
	/// Copies every property of one set of SSH options onto another: the scalars one by one, the pins of <see cref="SshOptions.HostKeyFingerprints"/> as new entries and a deep copy of
	/// <see cref="SshOptions.JumpHost"/>. The copy is typed for the reason given at <see cref="CopyOptions"/>; <c>NetTillerWorkerHostTests</c> fails until a property added later is copied here.
	/// </summary>
	/// <param name="source">The options to copy from.</param>
	/// <param name="target">The options to copy onto (typically the fresh instance <c>UseSshProtocol</c> hands to its configure callback).</param>
	public static void CopySshOptions(SshOptions source, SshOptions target)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(target);

		target.HostKeyVerification = source.HostKeyVerification;
		target.DefaultPort = source.DefaultPort;
		target.KeepAliveInterval = source.KeepAliveInterval;
		target.AllowKeyboardInteractive = source.AllowKeyboardInteractive;
		target.MaxConcurrentChannels = source.MaxConcurrentChannels;
		target.ConfigureConnectionInfo = source.ConfigureConnectionInfo;
		target.HostKeyFingerprints.Clear();
		foreach (KeyValuePair<string, string> pin in source.HostKeyFingerprints)
		{
			target.HostKeyFingerprints[pin.Key] = pin.Value;
		}

		target.JumpHost = source.JumpHost is { } jumpHost
			? new SshJumpHostOptions
			{
				Host = jumpHost.Host,
				Port = jumpHost.Port,
				Username = jumpHost.Username,
				Password = jumpHost.Password,
				PrivateKey = jumpHost.PrivateKey,
				PrivateKeyPath = jumpHost.PrivateKeyPath,
				PrivateKeyPassphrase = jumpHost.PrivateKeyPassphrase,
			}
			: null;
	}
}
