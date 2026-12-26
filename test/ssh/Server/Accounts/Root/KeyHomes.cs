// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>Writes into the home folders of the accounts that container-setup.sh makes. Never used outside that container.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
internal static class KeyHomes
{
	public const string ALICE = "goldbull-alice";
	public const string BOB = "goldbull-bob";
	public const string TOOR = "goldbull-toor";

	/// <summary>The folder above the homes. Paths are composed from it: a committed file cites no home folder.</summary>
	public const string HOMES = "/home";
	public const string TYPE = "ecdsa-sha2-nistp256";

	/// <summary>The mode of a folder that only its owner changes.</summary>
	public const string FOLDER = "700";

	/// <summary>The mode of a file that only its owner reads and changes.</summary>
	public const string FILE = "600";

	public static void SkipUnlessContainer() => Assert.SkipUnless(
		OperatingSystem.IsLinux() && Environment.IsPrivilegedProcess && Directory.Exists(Home(ALICE)),
		"Needs root on Linux and the accounts of container-setup.sh.");

	public static string Home(string user) => Path.Combine(HOMES, user);

	/// <summary>Gives the account a new home without any key.</summary>
	public static void Reset(string user)
	{
		string home = Home(user);

		if (new FileInfo(home).LinkTarget is not null)
		{
			File.Delete(home);
		}
		else if (Directory.Exists(home))
		{
			Directory.Delete(home, recursive: true);
		}

		MakeFolder(user, home);
	}

	public static void MakeFolder(string owner, string path)
	{
		_ = Directory.CreateDirectory(path);
		Own(owner, path, FOLDER);
	}

	/// <summary>Makes a public key that no other call makes, as a line of the text file.</summary>
	public static (string Line, byte[] Blob) NewKey()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		ECPoint q = key.ExportParameters(includePrivateParameters: false).Q;
		// RFC 5656 section 3.1: the key type, the curve and the point, each as a length and its bytes.
		byte[] blob = [.. Field(Encoding.ASCII.GetBytes(TYPE)), .. Field("nistp256"u8), .. Field([4, .. q.X!, .. q.Y!])];

		return ($"{TYPE} {Convert.ToBase64String(blob)} test\n", blob);

		static byte[] Field(ReadOnlySpan<byte> value)
		{
			byte[] field = new byte[sizeof(uint) + value.Length];
			BinaryPrimitives.WriteUInt32BigEndian(field, (uint)value.Length);
			value.CopyTo(field.AsSpan(sizeof(uint)));

			return field;
		}
	}

	/// <summary>Writes a file below the home of an account, with its folders, all of them the account's.</summary>
	public static string Write(string user, string relative, string content)
	{
		string path = Path.Combine(Home(user), relative);
		string folder = Path.GetDirectoryName(path)!;

		if (!Directory.Exists(folder))
		{
			MakeFolder(user, folder);
		}

		File.WriteAllText(path, content);
		Own(user, path, FILE);

		return path;
	}

	public static void Own(string owner, string path, string mode)
	{
		Run("chown", "-h", owner + ":", path);
		Run("chmod", mode, path);
	}

	public static void Run(string program, params string[] arguments)
	{
		using Process process = Process.Start(new ProcessStartInfo(program, arguments))!;
		process.WaitForExit();
		Assert.Equal(0, process.ExitCode);
	}
}
