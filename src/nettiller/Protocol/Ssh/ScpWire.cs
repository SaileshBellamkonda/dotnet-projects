// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Globalization;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The text of the SCP protocol: the header lines, the quoting of the path in the command, and the limits that keep a hostile peer from making the client allocate or loop.
/// </summary>
/// <remarks>
/// <para>
/// SCP has no specification beyond the behaviour of the reference implementation, so this class implements the subset the client needs and refuses the rest. After the command
/// (<c>scp -t path</c> to receive a file on the device, <c>scp -f path</c> to send one) both sides exchange single acknowledgement bytes: <c>0</c> is success, <c>1</c> a warning and <c>2</c> a fatal error, each
/// of the last two followed by a text line that is device text and is never read into a message. A file is announced by one line, <c>C&lt;mode&gt; &lt;size&gt; &lt;name&gt;</c> and a line feed, followed by exactly
/// <c>size</c> bytes and a single <c>0</c> byte from the sender. A <c>T</c> line (modification and access times) may come before it; <c>D</c> and <c>E</c> lines belong to directories, which a transfer of one file never
/// uses.
/// </para>
/// </remarks>
internal static class ScpWire
{
	/// <summary>The acknowledgement byte for success.</summary>
	internal const byte ACK_OK = 0;

	/// <summary>The acknowledgement byte for a warning; a text line follows.</summary>
	internal const byte ACK_WARNING = 1;

	/// <summary>The acknowledgement byte for a fatal error; a text line follows.</summary>
	internal const byte ACK_FATAL = 2;

	/// <summary>The most bytes a header or message line may have, the line feed included.</summary>
	internal const int MAX_LINE_LENGTH = 4096;

	/// <summary>The longest remote path the client puts into a command line.</summary>
	internal const int MAX_PATH_LENGTH = 4096;

	/// <summary>The mode a file is created with when the caller names none: <c>rw-r--r--</c>.</summary>
	internal const UnixFileMode DEFAULT_MODE = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

	private const string FALLBACK_NAME = "upload";

	/// <summary>Builds the command line that makes the device receive a file.</summary>
	/// <param name="remotePath">The path the file is written to.</param>
	/// <returns>The command, with the path quoted for a POSIX shell when it needs it.</returns>
	/// <exception cref="DeviceFileTransferException">The path cannot be put into a command line safely.</exception>
	internal static string ReceiveCommand(string remotePath) => $"scp -t {QuotePath(remotePath)}";

	/// <summary>Builds the command line that makes the device send a file.</summary>
	/// <param name="remotePath">The path of the file.</param>
	/// <returns>The command, with the path quoted for a POSIX shell when it needs it.</returns>
	/// <exception cref="DeviceFileTransferException">The path cannot be put into a command line safely.</exception>
	internal static string SendCommand(string remotePath) => $"scp -f {QuotePath(remotePath)}";

	/// <summary>Checks a remote path and quotes it for the command line.</summary>
	/// <param name="remotePath">The path.</param>
	/// <returns>The path as it stands when every character is safe in a shell word, else in single quotes with each single quote written as <c>'\''</c>.</returns>
	/// <exception cref="DeviceFileTransferException">The path is empty, too long, starts with a dash (an option for the remote command), or holds a control character.</exception>
	/// <remarks>
	/// <para>
	/// The quoting is for a POSIX shell, which is what a network device that offers SCP runs the command in, and it is the same text the device needs when it is not a shell at all (a path of
	/// safe characters, such as <c>flash:/image.bin</c>, is passed without quotes). A backslash inside single quotes is read literally by POSIX shells, so the caller refuses it for shells that do not.
	/// </para>
	/// </remarks>
	internal static string QuotePath(string remotePath)
	{
		ArgumentNullException.ThrowIfNull(remotePath);

		if (remotePath.Length == 0 || remotePath.Length > MAX_PATH_LENGTH)
		{
			throw new DeviceFileTransferException("The remote path cannot be used in an SCP command.");
		}

		if (remotePath[0] == '-')
		{
			throw new DeviceFileTransferException("The remote path of an SCP transfer cannot start with a dash.");
		}

		bool needsQuotes = false;
		foreach (char c in remotePath)
		{
			if (char.IsControl(c))
			{
				throw new DeviceFileTransferException("The remote path cannot be used in an SCP command.");
			}

			needsQuotes |= !IsSafeInWord(c);
		}

		return needsQuotes ? $"'{remotePath.Replace("'", "'\\''", StringComparison.Ordinal)}'" : remotePath;
	}

	/// <summary>Builds the header line of a file that is sent to the device.</summary>
	/// <param name="mode">The permissions of the new file; only the nine permission bits are sent.</param>
	/// <param name="size">The number of bytes that follow.</param>
	/// <param name="remotePath">The path the file goes to; its last segment is the name in the line.</param>
	/// <returns>The line, with the line feed.</returns>
	internal static byte[] FormatFileHeader(UnixFileMode mode, long size, string remotePath)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(size);
		ArgumentNullException.ThrowIfNull(remotePath);

		int bits = (int)mode & 0x1FF;
		string line = string.Create(CultureInfo.InvariantCulture, $"C{Convert.ToString(bits, 8).PadLeft(4, '0')} {size} {NameOf(remotePath)}\n");
		return Encoding.UTF8.GetBytes(line);
	}

	/// <summary>Parses the rest of a file header line, after its <c>C</c>.</summary>
	/// <param name="line">The line without the <c>C</c> and without the line feed.</param>
	/// <param name="size">The number of bytes the sender announced.</param>
	/// <returns><see langword="true"/> when the line is a mode of three or four octal digits, a space, a size in decimal digits, a space and a non-empty name.</returns>
	/// <remarks>The mode and the name are checked for their shape and then dropped: the client decides the mode and the place of the file, never the device.</remarks>
	internal static bool TryParseFileHeader(ReadOnlySpan<byte> line, out long size)
	{
		size = 0;

		int firstSpace = line.IndexOf((byte)' ');
		if (firstSpace is not (3 or 4) || !AllOctal(line[..firstSpace]))
		{
			return false;
		}

		ReadOnlySpan<byte> rest = line[(firstSpace + 1)..];
		int secondSpace = rest.IndexOf((byte)' ');
		if (secondSpace <= 0 || secondSpace == rest.Length - 1)
		{
			return false;
		}

		ReadOnlySpan<byte> digits = rest[..secondSpace];
		foreach (byte b in digits)
		{
			if (b is < (byte)'0' or > (byte)'9')
			{
				return false;
			}
		}

		return Utf8Parser.TryParse(digits, out size, out int consumed) && consumed == digits.Length && size >= 0;
	}

	/// <summary>Checks the rest of a time line, after its <c>T</c>.</summary>
	/// <param name="line">The line without the <c>T</c> and without the line feed.</param>
	/// <returns><see langword="true"/> when the line is four decimal numbers separated by single spaces.</returns>
	internal static bool IsTimeLine(ReadOnlySpan<byte> line)
	{
		int fields = 1;
		bool digit = false;
		foreach (byte b in line)
		{
			if (b == (byte)' ')
			{
				if (!digit)
				{
					return false;
				}

				fields++;
				digit = false;
			}
			else if (b is >= (byte)'0' and <= (byte)'9')
			{
				digit = true;
			}
			else
			{
				return false;
			}
		}

		return digit && fields == 4;
	}

	/// <summary>Takes the name of the file out of a remote path for the header line.</summary>
	/// <param name="remotePath">The path.</param>
	/// <returns>The part after the last slash or colon, or a fixed name when there is none.</returns>
	internal static string NameOf(string remotePath)
	{
		int cut = remotePath.AsSpan().LastIndexOfAny('/', ':');
		string name = cut >= 0 ? remotePath[(cut + 1)..] : remotePath;
		return name.Length == 0 || name is "." or ".." ? FALLBACK_NAME : name;
	}

	private static bool IsSafeInWord(char c) =>
		c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '@' or '%' or '+' or '=' or ':' or ',' or '.' or '/' or '-';

	private static bool AllOctal(ReadOnlySpan<byte> digits)
	{
		foreach (byte b in digits)
		{
			if (b is < (byte)'0' or > (byte)'7')
			{
				return false;
			}
		}

		return true;
	}
}
