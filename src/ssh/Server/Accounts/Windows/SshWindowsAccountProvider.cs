// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

using static GoldBull.Ssh.Server.Accounts.Windows.SshWindowsAccountsNative;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Finds Windows accounts, of this computer or of a domain, by the forms of <see cref="SshWindowsAccountName"/>.</summary>
/// <remarks>
/// <para>
/// The system is asked with LookupAccountName. Only a user account is found: no group, well-known identity or computer.
/// From there on an account is known by its security identifier, which <see cref="SshAccount.Id"/> holds. The name is that
/// of the system, <c>name</c> for an account of this computer and <c>DOMAIN\name</c> for one of a domain. The groups are
/// the local groups of the account, those held through other groups included.
/// </para>
/// <para>
/// <see cref="SshAccount.HomeDirectory"/> is empty: the system tells the profile folder to the holder of a token of the
/// account only.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
internal sealed class SshWindowsAccountProvider(SshOperatingSystemAccountOptions options) : ISshAccountProvider
{
	// A domain that does not answer holds this many threads and no more.
	private readonly SemaphoreSlim _lookups = new(Math.Max(1, options.MaximumAccountLookups));

	/// <inheritdoc />
	public async ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);

		if (SshWindowsAccountName.Parse(userName) is not { } name)
		{
			return null;
		}

		await _lookups.WaitAsync(cancellationToken).ConfigureAwait(false);

		// The caller then gives up the wait, not the call, which keeps its slot until it returns: hence no token here.
		Task<SshAccount?> lookup = Task.Run(
			() =>
			{
				try
				{
					return Find(name);
				}
				finally
				{
					_ = _lookups.Release();
				}
			},
			CancellationToken.None);

		return await lookup.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Asks the system, on the calling thread.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The account, or <see langword="null"/>.</returns>
	/// <exception cref="IOException">Thrown when the system cannot be asked.</exception>
	internal static SshAccount? Find(SshWindowsAccountName name)
	{
		SecurityIdentifier machine = MachineSid();
		string asked = name.Principal ? $"{name.User}@{name.Domain}" : $"{name.Domain ?? Environment.MachineName}\\{name.User}";

		if (Lookup(asked) is not (SecurityIdentifier sid, SID_TYPE_USER))
		{
			return null;
		}

		bool local = sid.AccountDomainSid == machine;

		// A bare name is one of this computer only, and a user principal name one of a domain only.
		if ((name.IsBare && !local) || (name.Principal && local))
		{
			return null;
		}

		(string account, string domain) = NameOf(sid);
		string canonical = local ? account : $"{domain}\\{account}";

		return new SshAccount
		{
			Name = canonical,
			Id = sid.Value,
			HomeDirectory = "",
			Shell = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
			Groups = GroupsOf(canonical),
		};
	}

	/// <summary>Gets the security identifier of the account database of this computer.</summary>
	/// <returns>The identifier its accounts start with.</returns>
	/// <exception cref="IOException">Thrown when the system refuses the question.</exception>
	internal static SecurityIdentifier MachineSid()
	{
		int error = GetModals(server: null, level: 2, out nint buffer);

		if (error != 0)
		{
			throw Failed("NetUserModalsGet", error);
		}

		try
		{
			return new SecurityIdentifier(Marshal.PtrToStructure<DomainModals>(buffer).Sid);
		}
		finally
		{
			_ = Free(buffer);
		}
	}

	// Null for a name that stands for nothing.
	private static (SecurityIdentifier Sid, int Use)? Lookup(string name)
	{
		int sidLength = 0;
		int domainLength = 0;

		if (!LookupAccountName(system: null, name, sid: null, ref sidLength, domain: null, ref domainLength, out _))
		{
			int error = Marshal.GetLastPInvokeError();

			if (error == ERROR_NONE_MAPPED)
			{
				return null;
			}

			if (error != ERROR_INSUFFICIENT_BUFFER)
			{
				throw Failed("LookupAccountName", error);
			}
		}

		byte[] sid = new byte[sidLength];
		char[] domain = new char[domainLength];

		return LookupAccountName(system: null, name, sid, ref sidLength, domain, ref domainLength, out int use)
			? (new SecurityIdentifier(sid, 0), use)
			: throw Failed("LookupAccountName", Marshal.GetLastPInvokeError());
	}

	private static (string Name, string Domain) NameOf(SecurityIdentifier identifier)
	{
		byte[] sid = new byte[identifier.BinaryLength];
		identifier.GetBinaryForm(sid, 0);
		char[] name = new char[256];
		char[] domain = new char[256];
		int nameLength = name.Length;
		int domainLength = domain.Length;

		return LookupAccountSid(system: null, sid, name, ref nameLength, domain, ref domainLength, out _)
			? (new string(name, 0, nameLength), new string(domain, 0, domainLength))
			: throw Failed("LookupAccountSid", Marshal.GetLastPInvokeError());
	}

	private static List<SshAccountGroup> GroupsOf(string account)
	{
		int error = GetUserLocalGroups(
			server: null, account, level: 0, LG_INCLUDE_INDIRECT, out nint buffer, MAX_PREFERRED_LENGTH, out int count, out _);

		try
		{
			if (error != 0)
			{
				throw Failed("NetUserGetLocalGroups", error);
			}

			List<SshAccountGroup> groups = new(count);

			// Each element is a structure of one pointer to a name.
			for (int i = 0; i < count; i++)
			{
				string group = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, i * nint.Size)) ?? "";

				// Built-in groups are not of this computer's account database, and are found by their bare name.
				(SecurityIdentifier sid, _) = Lookup(group) ?? throw Failed("LookupAccountName of a group", ERROR_NONE_MAPPED);
				groups.Add(new SshAccountGroup(sid.Value, group));
			}

			return groups;
		}
		finally
		{
			if (buffer != 0)
			{
				_ = Free(buffer);
			}
		}
	}
}
