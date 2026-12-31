// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The device side of SCP for the in-process server: an <c>scp -t</c> sink that stores what it is sent and an <c>scp -f</c> source that serves a dictionary of files, each of which can be made to fail
/// in the ways a real device does.
/// </summary>
/// <remarks>
/// <para>
/// The script is attached to a <see cref="CarrierServer"/> through <see cref="CarrierServerOptions.ExecHandler"/>. It plays the protocol from the other end, written from the description of the
/// protocol and not from the client under test: acknowledgement bytes, the header line, the data, the trailing zero byte. Every refusal carries <see cref="MARKER"/> in its text, so a test proves that
/// device text reaches no message. The protocol is lock-step (nothing here depends on data that arrives after the client has gone). The input is consumed as it arrives, also by a device that no longer answers.
/// </para>
/// </remarks>
internal sealed partial class ScpScript
{
	/// <summary>The text every refusal of the script carries; a message of the client must never contain it.</summary>
	internal const string MARKER = "DEVICE-TEXT-MARKER-7f3a";

	private const int MAX_PACKET_BYTES = 16 * 1024;

	private int _open;

	private int _ready;

	private int _headerGateWaiting;

	/// <summary>The ways the device can misbehave.</summary>
	internal enum ScpFault
	{
		/// <summary>The device plays the protocol correctly.</summary>
		None,

		/// <summary>The device refuses at once with a fatal error line, before the client said anything (a refused path), and ends the command.</summary>
		RefuseAtStart,

		/// <summary>A sink that accepted the start refuses the header with a warning line.</summary>
		RefuseAfterHeader,

		/// <summary>The device refuses with a fatal error line in place of the final acknowledgement or the status byte.</summary>
		RefuseAtEnd,

		/// <summary>The device answers with text that is not the protocol (a banner printed by a login script).</summary>
		GarbageAtStart,

		/// <summary>The command ends without a byte (no <c>scp</c> program); the exit status is <see cref="ScpScript.ExitStatus"/>.</summary>
		CloseAtStart,

		/// <summary>The device stops answering after <see cref="ScpScript.StallAfterBytes"/> bytes of data and keeps the channel open.</summary>
		StallAfterBytes,

		/// <summary>The device never says anything and keeps the channel open.</summary>
		Hold,

		/// <summary>A source announces a file and ends the channel after half of the data.</summary>
		ShortData,

		/// <summary>A source sends a time line before the file header.</summary>
		TimeLineFirst,

		/// <summary>A source sends the header of a directory.</summary>
		DirectoryHeader,

		/// <summary>A source sends a file header whose size is not a number.</summary>
		BadHeader,

		/// <summary>A source sends a header line that never ends.</summary>
		LongLine,

		/// <summary>A source announces a second file after the first.</summary>
		TwoFiles,
		BadTimeLine,
		CutHeader,
		NeverClose,
	}

	/// <summary>Gets the files of the device by path; an upload adds to them and a download serves from them.</summary>
	/// <value>The files.</value>
	internal ConcurrentDictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the files the sink received completely, in order.</summary>
	/// <value>The uploads.</value>
	internal ConcurrentQueue<ReceivedFile> Uploads { get; } = new();

	/// <summary>Gets or sets the fault the next channels play.</summary>
	/// <value><see cref="ScpFault.None"/> by default.</value>
	internal ScpFault Fault { get; set; }

	/// <summary>Gets or sets a task that the device waits for before its first byte of the protocol: a device that is slow to start.</summary>
	/// <value><see langword="null"/> (no wait) by default. A test completes the source of the task to let the device answer.</value>
	internal Task? StartGate { get; set; }

	/// <summary>Gets or sets a task that a source waits for after the time line of <see cref="ScpFault.TimeLineFirst"/> has been acknowledged and before it sends the file header.</summary>
	/// <value><see langword="null"/> (no wait) by default.</value>
	internal Task? HeaderGate { get; set; }

	/// <summary>Gets whether a source is waiting for <see cref="HeaderGate"/>, which is after the client acknowledged the time line.</summary>
	/// <value><see langword="true"/> from the moment the source reaches the gate.</value>
	internal bool HeaderGateWaiting => Volatile.Read(ref _headerGateWaiting) != 0;

	/// <summary>Gets or sets the number of data bytes after which <see cref="ScpFault.StallAfterBytes"/> stops answering.</summary>
	/// <value>1024 by default.</value>
	internal int StallAfterBytes { get; set; } = 1024;

	/// <summary>Gets or sets the exit status of <see cref="ScpFault.CloseAtStart"/>.</summary>
	/// <value>127, the status of a shell that has no such program, by default.</value>
	internal uint ExitStatus { get; set; } = 127;

	/// <summary>Gets the number of exec channels that the server has opened and the client has not closed yet.</summary>
	/// <value>A count.</value>
	internal int OpenChannels => Volatile.Read(ref _open);

	/// <summary>Gets the number of channels that reached the first byte of the protocol (the device was ready).</summary>
	/// <value>A count.</value>
	internal int ReadyChannels => Volatile.Read(ref _ready);

	/// <summary>Handles an exec request when it is an <c>scp</c> command.</summary>
	/// <param name="channel">The channel of the request.</param>
	/// <param name="command">The command text, as the shell of the device would receive it.</param>
	/// <param name="shutdown">Ends the script when the server stops.</param>
	/// <returns>The program of the channel when the command was an SCP command and the script took it; otherwise <see langword="null"/>.</returns>
	[SuppressMessage("Usage", "RCS1210:Return completed task instead of returning null", Justification = "Null says that the command is not one of this handler.")]
	internal Task? Handle(LibraryChannel channel, string command, CancellationToken shutdown)
	{
		bool sink = command.StartsWith("scp -t ", StringComparison.Ordinal);
		if (!sink && !command.StartsWith("scp -f ", StringComparison.Ordinal))
		{
			return null;
		}

		string path = ShellWord(command[7..]);
		Peer peer = new(this, channel, path, shutdown);
		_ = Interlocked.Increment(ref _open);

		// The count goes down when the client closes the channel. A connection that ends as a whole closes nothing.
		ISshConnection connection = channel.Connection;
		_ = channel.Closed.ContinueWith(
			closed =>
			{
				if (!connection.Closed.IsCompleted)
				{
					_ = Interlocked.Decrement(ref _open);
				}
			},
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
		return Task.Run(() => peer.RunAsync(sink), CancellationToken.None);
	}

	/// <summary>Reads one word the way a POSIX shell does: single quotes, an escaped character outside quotes.</summary>
	/// <param name="text">The text after the program and its option.</param>
	/// <returns>The word after quote removal.</returns>
	internal static string ShellWord(string text)
	{
		StringBuilder word = new();
		bool quoted = false;
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if (quoted)
			{
				if (c == '\'')
				{
					quoted = false;
				}
				else
				{
					_ = word.Append(c);
				}
			}
			else if (c == '\'')
			{
				quoted = true;
			}
			else if (c == '\\' && i + 1 < text.Length)
			{
				_ = word.Append(text[++i]);
			}
			else
			{
				_ = word.Append(c);
			}
		}

		return word.ToString();
	}

	/// <summary>A file the sink received.</summary>
	/// <param name="Path">The path the client named in the command.</param>
	/// <param name="Header">The header line without its line feed.</param>
	/// <param name="Content">The bytes.</param>
	/// <param name="Trailer">The byte the client sent after the data.</param>
	internal sealed record ReceivedFile(string Path, string Header, byte[] Content, byte Trailer);
}
