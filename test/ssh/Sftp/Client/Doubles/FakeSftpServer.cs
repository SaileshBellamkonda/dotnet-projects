// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests.Doubles;

/// <summary>
/// The server end of a <see cref="FakeConnection"/>: it answers from files in memory, records each request and lets a
/// test answer one itself.
/// </summary>
internal sealed class FakeSftpServer : IAsyncDisposable
{
	private readonly CancellationTokenSource _stop = new();
	private readonly Channel<FakeRequest> _arrived = System.Threading.Channels.Channel.CreateUnbounded<FakeRequest>();
	private readonly Dictionary<string, (string Path, uint Flags)> _handles = [];
	private readonly SemaphoreSlim _writing = new(1, 1);
	private readonly HashSet<string> _listed = [];
	private Task _serving = Task.CompletedTask;
	private int _nextHandle;

	// What INIT and the answer agreed on.
	private int _agreed = 3;

	public FakeConnection Connection { get; } = new();

	/// <summary>Gets or sets the highest version the server answers.</summary>
	public int Version { get; set; } = 3;

	/// <summary>Gets or sets the version the answer names, when it is not the lower of both.</summary>
	public int? AnswerVersion { get; set; }

	public List<(string Name, byte[] Data)> Extensions { get; } = [];

	/// <summary>Gets the files by absolute path.</summary>
	public Dictionary<string, MemoryStream> Files { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the names each folder lists.</summary>
	public Dictionary<string, List<string>> Folders { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the paths that are symbolic links.</summary>
	public HashSet<string> Links { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets where the links that lead somewhere lead, as absolute paths.</summary>
	public Dictionary<string, string> Targets { get; } = new(StringComparer.Ordinal);

	public ConcurrentQueue<FakeRequest> Requests { get; } = new();

	/// <summary>Gets or sets the answer of a test: the packets to send, or <see langword="null"/> for the usual one.</summary>
	public Func<FakeRequest, IReadOnlyList<byte[]>?>? Override { get; set; }

	/// <summary>Gets or sets the most bytes one <c>READ</c> is answered with.</summary>
	public int MaximumReadLength { get; set; } = 32768;

	/// <summary>Gets or sets the longname every entry of a version 3 listing has.</summary>
	public string? Longname { get; set; }

	/// <summary>Opens a client on the connection while the server answers.</summary>
	public async Task<ISshSftpClient> OpenClientAsync(CancellationToken cancellationToken, SshSftpClientOptions? options = null)
	{
		SshSftpClientFactory factory = new(options ?? new SshSftpClientOptions { Enabled = true });
		Start();

		return await factory.OpenAsync(Connection, cancellationToken);
	}

	public void Start() => _serving = Task.Run(() => ServeAsync(_stop.Token));

	/// <summary>Waits for the next request that arrived.</summary>
	public ValueTask<FakeRequest> NextAsync(CancellationToken cancellationToken) => _arrived.Reader.ReadAsync(cancellationToken);

	/// <summary>Waits for the next request of a type and passes over the others.</summary>
	public async Task<FakeRequest> NextAsync(byte type, CancellationToken cancellationToken)
	{
		FakeRequest request = await NextAsync(cancellationToken);

		while (request.Type != type)
		{
			request = await NextAsync(cancellationToken);
		}

		return request;
	}

	/// <summary>Waits a while for the next request of a type; <see langword="null"/> when none came.</summary>
	public async Task<FakeRequest?> NextWithinAsync(byte type, TimeSpan pause, CancellationToken cancellationToken)
	{
		using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		waiting.CancelAfter(pause);

		try
		{
			return await NextAsync(type, waiting.Token);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return null;
		}
	}

	public async Task SendAsync(byte[] packet, CancellationToken cancellationToken)
	{
		await _writing.WaitAsync(cancellationToken);

		try
		{
			await Connection.Peer.Stream.WriteAsync(Frame(packet), cancellationToken);
			await Connection.Peer.Stream.FlushAsync(cancellationToken);
		}
		finally
		{
			_writing.Release();
		}
	}

	/// <summary>Reads until the client closes its end.</summary>
	/// <returns><see langword="true"/> once the client has closed.</returns>
	public async Task<bool> ClientClosedAsync(CancellationToken cancellationToken)
	{
		await Task.WhenAny(Connection.Closed, _serving).WaitAsync(cancellationToken);

		return true;
	}

	public IEnumerable<FakeRequest> Received(byte type) => Requests.Where(request => request.Type == type);

	/// <summary>Gets the requests of an extension.</summary>
	public IEnumerable<FakeRequest> ReceivedExtension(string name) =>
		Received(EXTENDED).Where(request => request.Read().ReadText() == name);

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		await Connection.DisposeAsync();
		await _serving.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_stop.Dispose();
		_writing.Dispose();
	}

	private async Task ServeAsync(CancellationToken cancellationToken)
	{
		byte[] length = new byte[4];

		while (await Connection.Peer.Stream.ReadAtLeastAsync(length, 4, throwOnEndOfStream: false, cancellationToken) == 4)
		{
			byte[] packet = new byte[BinaryPrimitives.ReadUInt32BigEndian(length)];
			await Connection.Peer.Stream.ReadExactlyAsync(packet, cancellationToken);

			FakeRequest request = new(packet[0], BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(1)), packet[5..]);
			Requests.Enqueue(request);
			_arrived.Writer.TryWrite(request);

			foreach (byte[] reply in Override?.Invoke(request) ?? [Answer(request)])
			{
				await SendAsync(reply, cancellationToken);
			}
		}
	}

	private byte[] Answer(FakeRequest request)
	{
		if (request.Type == INIT)
		{
			_agreed = AnswerVersion ?? Math.Min((int)request.Id, Version);

			return SftpPackets.Version((uint)_agreed, Extensions);
		}

		int version = _agreed;
		PeerDataReader body = request.Read();
		uint id = request.Id;

		switch (request.Type)
		{
			case OPEN:
				return Open(id, version, body);

			case CLOSE:
				_handles.Remove(body.ReadText());

				return Status(id, OK);

			case READ:
				return Read(id, body);

			case WRITE:
				MemoryStream target = Files[_handles[body.ReadText()].Path];
				target.Position = (long)body.ReadUInt64();
				target.Write(body.ReadString().Span);

				return Status(id, OK);

			case STAT or LSTAT:
				return Describe(id, version, Resolve(body.ReadText(), request.Type == STAT), request.Type == LSTAT);

			case FSTAT:
				return Describe(id, version, _handles[body.ReadText()].Path, noFollow: false);

			case OPENDIR:
				string folder = Resolve(body.ReadText(), followLast: true);

				return Folders.ContainsKey(folder) ? NewHandle(id, folder, 0) : Status(id, NO_SUCH_FILE);

			case READDIR:
				return List(id, version, body.ReadText());

			case REALPATH:
				string path = body.ReadText();
				string full = path.StartsWith('/') ? path : $"/users/tester/{path}".TrimEnd('/', '.');

				return Names(id, version, [(Resolve(full, followLast: true), DIRECTORY, 0)], Longname);

			case READLINK:
				return Names(id, version, [(Targets[Resolve(body.ReadText(), followLast: false)], SYMLINK, 0)], Longname);

			case MKDIR:
				return Folders.TryAdd(body.ReadText(), []) ? Status(id, OK) : Status(id, FAILURE);

			case REMOVE:
				Files.Remove(body.ReadText());

				return Status(id, OK);

			case RENAME:
				return Rename(id, version, body);

			case SETSTAT or FSETSTAT or RMDIR or SYMBOLIC_LINK or LINK or BLOCK or UNBLOCK:
				return Status(id, OK);

			case EXTENDED:
				return Extension(id, body);

			default:
				return Status(id, OP_UNSUPPORTED);
		}
	}

	private string Resolve(string path, bool followLast)
	{
		if (Targets.Count == 0)
		{
			return path;
		}

		string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		string resolved = string.Empty;

		for (int i = 0; i < parts.Length; i++)
		{
			resolved = $"{resolved}/{parts[i]}";

			if ((followLast || i < parts.Length - 1) && Targets.TryGetValue(resolved, out string? target))
			{
				resolved = target;
			}
		}

		return resolved;
	}

	// A target that is there stays unless a version 5 request says to replace it.
	private byte[] Rename(uint id, int version, PeerDataReader body)
	{
		string from = body.ReadText();
		string to = body.ReadText();
		bool replace = version >= 5 && (body.ReadUInt32() & 1) != 0;

		if (Files.TryGetValue(from, out MemoryStream? file))
		{
			if (Files.ContainsKey(to) && !replace)
			{
				return Status(id, FAILURE);
			}

			Files.Remove(from);
			Files[to] = file;
		}

		return Status(id, OK);
	}

	private byte[] NewHandle(uint id, string path, uint flags)
	{
		string handle = $"h{++_nextHandle}";
		_handles[handle] = (path, flags);

		return Handle(id, Encoding.UTF8.GetBytes(handle));
	}

	private byte[] Open(uint id, int version, PeerDataReader body)
	{
		string path = Resolve(body.ReadText(), followLast: true);
		uint access = version >= 5 ? body.ReadUInt32() : 0;
		uint flags = body.ReadUInt32();

		// Version 3 and 4 have CREAT and TRUNC as bits; version 5 and 6 have a disposition in the low three bits.
		bool create = version >= 5 ? (flags & 0x7) is 0 or 1 or 3 : (flags & 0x8) != 0;
		bool truncate = version >= 5 ? (flags & 0x7) is 0 or 1 or 4 : (flags & 0x10) != 0;

		if (!Files.TryGetValue(path, out MemoryStream? file))
		{
			if (!create)
			{
				return Status(id, NO_SUCH_FILE);
			}

			Files[path] = file = new MemoryStream();
		}

		if (truncate)
		{
			file.SetLength(0);
		}

		return NewHandle(id, path, access);
	}

	private byte[] Read(uint id, PeerDataReader body)
	{
		MemoryStream file = Files[_handles[body.ReadText()].Path];
		long offset = (long)body.ReadUInt64();
		int length = (int)Math.Min(body.ReadUInt32(), (uint)MaximumReadLength);

		if (offset >= file.Length)
		{
			return Status(id, EOF);
		}

		return Data(id, file.ToArray().AsSpan((int)offset, (int)Math.Min(length, file.Length - offset)));
	}

	private byte[] Describe(uint id, int version, string path, bool noFollow)
	{
		if (noFollow && Links.Contains(path))
		{
			return Attributes(id, version, SYMLINK, 0);
		}

		if (Files.TryGetValue(path, out MemoryStream? file))
		{
			return Attributes(id, version, REGULAR, (ulong)file.Length);
		}

		return Folders.ContainsKey(path) || Links.Contains(path)
			? Attributes(id, version, DIRECTORY, 0)
			: Status(id, NO_SUCH_FILE);
	}

	private byte[] List(uint id, int version, string handle)
	{
		if (!_listed.Add(handle))
		{
			return Status(id, EOF);
		}

		string folder = _handles[handle].Path;
		List<(string, byte, ulong)> entries = [];

		foreach (string name in Folders[folder])
		{
			string path = $"{folder}/{name}";
			byte type = Links.Contains(path) ? SYMLINK : Folders.ContainsKey(path) ? DIRECTORY : REGULAR;
			ulong size = Files.TryGetValue(path, out MemoryStream? file) ? (ulong)file.Length : 0;
			entries.Add((name, type, size));
		}

		return Names(id, version, entries, Longname);
	}

	private byte[] Extension(uint id, PeerDataReader body)
	{
		string name = body.ReadText();

		if (name is not ("check-file-handle" or "check-file-name") || !Extensions.Exists(extension => extension.Name == "check-file"))
		{
			return Status(id, OP_UNSUPPORTED);
		}

		string target = body.ReadText();
		byte[] file = Files[name == "check-file-handle" ? _handles[target].Path : target].ToArray();
		_ = body.ReadText();
		long start = (long)body.ReadUInt64();
		long length = (long)body.ReadUInt64();
		int block = (int)body.ReadUInt32();

		int end = (int)(length == 0 ? file.Length : Math.Min(file.Length, start + length));
		int step = block == 0 ? Math.Max(1, end - (int)start) : block;
		PeerDataWriter reply = new PeerDataWriter().WriteString("sha256");

		for (int offset = (int)start; offset < end; offset += step)
		{
			reply.WriteRaw(SHA256.HashData(file.AsSpan(offset, Math.Min(step, end - offset))));
		}

		return ExtendedReply(id, reply.ToArray());
	}
}
