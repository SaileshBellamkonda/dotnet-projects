// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>Whose process is at the other end of a loopback connection, as Windows tells it.</summary>
/// <remarks>
/// <para>
/// Every account of the computer reaches a loopback port. The table of TCP connections names the process that owns each
/// end, and the system lets the process of an account open the processes of that account only, unless it holds the debug
/// privilege. So whatever cannot be found or opened is not the account's.
/// </para>
/// <para>
/// Specification: none (GoldBull design). Calls, Microsoft Learn:
/// <see href="https://learn.microsoft.com/en-us/windows/win32/api/iphlpapi/nf-iphlpapi-getextendedtcptable">GetExtendedTcpTable</see>,
/// <see href="https://learn.microsoft.com/en-us/windows/win32/api/tcpmib/ns-tcpmib-mib_tcprow_owner_pid">MIB_TCPROW_OWNER_PID</see>,
/// <see href="https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-openprocess">OpenProcess</see> and
/// <see href="https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-openprocesstoken">OpenProcessToken</see>.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static partial class SshUserPeerOwner
{
	// AF_INET, and TCP_TABLE_OWNER_PID_CONNECTIONS of TCP_TABLE_CLASS.
	private const int IPV4 = 2;
	private const int CONNECTIONS_WITH_OWNERS = 4;
	private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
	private const uint INSUFFICIENT_BUFFER = 122;
	// MIB_TCPROW_OWNER_PID: state, local address and port, remote address and port, process, each of four octets.
	private const int ROW = 24;

	/// <summary>Says whether a connection to a loopback listener comes from a process of this account.</summary>
	/// <param name="originator">Where the connection comes from.</param>
	/// <param name="listener">Where it arrived.</param>
	public static bool IsOwnAccount(SshForwardingEndpoint? originator, SshForwardingEndpoint listener)
	{
		if (originator is not { } from
			|| !IPAddress.TryParse(from.Address, out IPAddress? peer)
			|| !IPAddress.TryParse(listener.Address, out IPAddress? local))
		{
			return false;
		}

		using WindowsIdentity current = WindowsIdentity.GetCurrent();

		return current.User is { } own
			&& OwnerOf(new IPEndPoint(peer, from.Port), new IPEndPoint(local, listener.Port)) is { } owner && own.Equals(owner);
	}

	/// <summary>The account of the process that owns the peer's end of an IPv4 connection.</summary>
	/// <param name="peer">The address and port of the peer.</param>
	/// <param name="listener">The address and port it connected to.</param>
	/// <returns>The account, or <see langword="null"/> when there is no such connection or its process does not open.</returns>
	public static SecurityIdentifier? OwnerOf(IPEndPoint peer, IPEndPoint listener)
	{
		if (peer.AddressFamily != AddressFamily.InterNetwork || listener.AddressFamily != AddressFamily.InterNetwork
			|| ProcessOf(peer, listener) is not { } id)
		{
			return null;
		}

		using SafeProcessHandle process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, inherit: false, id);

		if (process.IsInvalid
			|| !SshWindowsSeparationNative.OpenProcessToken(process.DangerousGetHandle(), SshWindowsSeparationNative.TOKEN_QUERY, out SafeAccessTokenHandle token))
		{
			return null;
		}

		using (token)
		{
			return SshWindowsToken.UserOf(token);
		}
	}

	private static uint? ProcessOf(IPEndPoint peer, IPEndPoint listener)
	{
		int size = 0;
		byte[] table = [];
		uint result = GetExtendedTcpTable(table, ref size, order: false, IPV4, CONNECTIONS_WITH_OWNERS, reserved: 0);

		// The table may have grown since its size was asked.
		for (int attempt = 0; result == INSUFFICIENT_BUFFER && attempt < 5; attempt++)
		{
			table = new byte[size + (16 * ROW)];
			size = table.Length;
			result = GetExtendedTcpTable(table, ref size, order: false, IPV4, CONNECTIONS_WITH_OWNERS, reserved: 0);
		}

		if (result != 0 || table.Length < sizeof(uint))
		{
			return null;
		}

		uint count = BinaryPrimitives.ReadUInt32LittleEndian(table);

		for (int i = 0; i < count && sizeof(uint) + ((i + 1) * ROW) <= table.Length; i++)
		{
			ReadOnlySpan<byte> row = table.AsSpan(sizeof(uint) + (i * ROW), ROW);

			// An address is its octets, and a port is in network byte order in the first two of its four.
			if (row.Slice(4, 4).SequenceEqual(peer.Address.GetAddressBytes())
				&& BinaryPrimitives.ReadUInt16BigEndian(row[8..]) == peer.Port
				&& row.Slice(12, 4).SequenceEqual(listener.Address.GetAddressBytes())
				&& BinaryPrimitives.ReadUInt16BigEndian(row[16..]) == listener.Port)
			{
				return BinaryPrimitives.ReadUInt32LittleEndian(row[20..]);
			}
		}

		return null;
	}

	[LibraryImport("iphlpapi.dll", EntryPoint = "GetExtendedTcpTable")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial uint GetExtendedTcpTable(
		Span<byte> table,
		ref int size,
		[MarshalAs(UnmanagedType.Bool)] bool order,
		int family,
		int tableClass,
		uint reserved);

	[LibraryImport("kernel32.dll", EntryPoint = "OpenProcess", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);
}
