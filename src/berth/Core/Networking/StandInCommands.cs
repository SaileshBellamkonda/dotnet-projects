#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace GoldBull.Berth.Networking;

/// <summary>
/// The images of the stand-ins and the commands they forward with.
/// </summary>
internal static class StandInCommands
{
	/// <summary>The Linux image, which holds <c>socat</c> (GPL-2.0 with the OpenSSL exception).</summary>
	public const string LinuxImage = "alpine/socat:1.8.0.3@sha256:beb4a68d9e4fe6b0f21ea774a0fde6c31f580dde6368939ed70100c5385b015e";

	/// <summary>The Linux image with the SSH server that forwarded ports and tunnels go through.</summary>
	public const string SshImage = "testcontainers/sshd:1.4.0@sha256:bdae17f702908bee93c877ab3e97eddd782e2fb5bdd23a9f29869b9a87b30acd";

	/// <summary>The text a Windows stand-in writes once it listens.</summary>
	public const string ReadyMessage = "berth-stand-in-ready";

	// socat closes the whole connection this long after one side ends its sending, by default after 0.5 s, which loses a
	// reply that takes longer; ten minutes outlasts any request of a test.
	private const int HalfCloseSeconds = 600;

	// The stock Windows image has no forwarder, so one is compiled from this C# source when the container starts.
	private const string ForwarderResource = "Berth/StandInForwarder";

	/// <summary>
	/// Gets the Windows image for a host, by the tag of its release.
	/// </summary>
	/// <param name="tag">The tag, <c>ltsc2022</c> or <c>ltsc2025</c>.</param>
	/// <returns>The image, pinned by digest.</returns>
	/// <exception cref="NotSupportedException">There is no pinned image for the tag.</exception>
	public static string WindowsImage(string tag) => tag switch
	{
		"ltsc2025" => "mcr.microsoft.com/windows/servercore:ltsc2025@sha256:ff9b3cd907a8ad1f2634cb194f9687eee3f78698a08c39abb66e9752876f3a95",
		"ltsc2022" => "mcr.microsoft.com/windows/servercore:ltsc2022@sha256:bd297a590b34334c6985e02727de43f3bdb9b7e4b0eed94c847321424f7f849a",
		_ => throw new NotSupportedException($"No stand-in image is pinned for Windows '{tag}'."),
	};

	/// <summary>
	/// Gets the shell script of a Linux stand-in.
	/// </summary>
	/// <param name="forwards">Each port to listen on, with where its connections go.</param>
	/// <returns>The script.</returns>
	public static string Linux(IEnumerable<(ushort Listen, string Host, ushort Port)> forwards)
		=> string.Join(" ", forwards.Select(static forward => string.Create(CultureInfo.InvariantCulture, $"socat -t {HalfCloseSeconds} TCP-LISTEN:{forward.Listen},fork,reuseaddr TCP:{forward.Host}:{forward.Port} &"))) + " wait";

	/// <summary>
	/// Gets the shell script of a stand-in that is reached through a tunnel: an SSH server that accepts remote forwards on
	/// every address, with the password of the variable <c>PASSWORD</c>.
	/// </summary>
	/// <param name="port">The port of the SSH server.</param>
	/// <returns>The script.</returns>
	public static string SshServer(ushort port)
		=> string.Create(CultureInfo.InvariantCulture, $"echo \"root:$PASSWORD\" | chpasswd && ssh-keygen -A && exec /usr/sbin/sshd -D -e -p {port} -o PermitRootLogin=yes -o PasswordAuthentication=yes -o AddressFamily=inet -o AllowTcpForwarding=yes -o GatewayPorts=yes");

	/// <summary>
	/// Gets the PowerShell script of a Windows stand-in.
	/// </summary>
	/// <param name="forwards">Each port to listen on, with where its connections go.</param>
	/// <returns>The script.</returns>
	public static string Windows(IEnumerable<(ushort Listen, string Host, ushort Port)> forwards)
	{
		StringBuilder script = new("$ErrorActionPreference='Stop'\nAdd-Type -TypeDefinition @'\n");
		_ = script.Append(ReadForwarder()).Append("\n'@\n$tasks = @()\n");

		foreach ((ushort listen, string host, ushort port) in forwards)
		{
			_ = script.Append(CultureInfo.InvariantCulture, $"$listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Any, {listen})\n$listener.Start()\n$tasks += [Forwarder]::Listen($listener, '{host}', {port})\n");
		}

		return script.Append("Write-Output '").Append(ReadyMessage).Append("'\n[System.Threading.Tasks.Task]::WaitAll($tasks)\n").ToString();
	}

	private static string ReadForwarder()
	{
		using Stream source = typeof(StandInCommands).Assembly.GetManifestResourceStream(ForwarderResource)
			?? throw new InvalidOperationException($"The assembly holds no resource '{ForwarderResource}'.");
		using StreamReader reader = new(source);

		return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd('\n');
	}
}
