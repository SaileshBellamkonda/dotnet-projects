// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>The accounts and reader processes of a key store, none of which is real.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
internal sealed class ReaderDoubles : ISshAccountProvider, ISshHelperProcessLauncher
{
	private const string SERVICE = "goldbull-ssh";

	/// <summary>Gets or sets the account whose readers neither answer nor end.</summary>
	public string? Hung { get; set; }

	/// <summary>Gets or sets what a reader answers in place of a key.</summary>
	public string? Refusal { get; set; }

	public List<Reader> Readers { get; } = [];

	public int ServiceLookups { get; private set; }

	public SshLinuxKeyReaderStore Store(SshOperatingSystemAccountOptions options) =>
		new(this, this, options, serverName: null, audit: null, TimeProvider.System);

	public ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		ServiceLookups += userName == SERVICE ? 1 : 0;
		// A name service that takes any case answers with its own spelling.
		userName = userName == "ALICE" ? "alice" : userName;
		string? id = userName switch { "alice" => "1000", "bob" => "1001", SERVICE => "900", _ => null };

		return new(id is null
			? null
			: new SshAccount { Name = userName, Id = id, HomeDirectory = "/srv/" + userName, Shell = "/bin/sh", Groups = [new(id, userName)] });
	}

	public string FindPamService(string? serverName) => "goldbull-ssh";

	public ValueTask<ISshHelperProcess> StartAsync(
		string role,
		SshHelperIdentity? identity,
		string? serverName,
		CancellationToken cancellationToken = default)
	{
		Reader reader = new(this) { Identity = identity };

		lock (Readers)
		{
			Readers.Add(reader);
		}

		return new(reader);
	}

	/// <summary>A reader process and, as its channel, what it says.</summary>
	internal sealed class Reader(ReaderDoubles doubles) : Stream, ISshHelperProcess
	{
		private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private MemoryStream? _answer;
		private bool _hung;

		public SshHelperIdentity? Identity { get; init; }

		public SshKeyReaderMessages.Request? Request { get; private set; }

		public bool Killed { get; private set; }

		public Task Exited => _ended.Task;

		public Stream Channel => this;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

		public void End() => _ = _ended.TrySetResult();

		public void Kill() => Killed = true;

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			using MemoryStream written = new(buffer.ToArray());
			Request = await SshKeyReaderMessages.ReadRequestAsync(written, SshLinuxKeyReaderStore.KeyTypes, cancellationToken);
			_hung = Request.Name == doubles.Hung;
			byte[] blob = [0, 0, 0, 7, .. "ssh-rsa"u8];
			SshKeyReaderMessages.Reply reply = doubles.Refusal is null
				? new([new SshAuthorizedKey { Key = new SshPublicKey { KeyType = "ssh-rsa", Blob = blob } }], Refusal: null, SshKeyFailure.Unspecified)
				: new([], doubles.Refusal, SshKeyFailure.UnsafePermissions);
			_answer = new MemoryStream();
			await SshKeyReaderMessages.WriteAsync(_answer, reply, cancellationToken);
			_answer.Position = 0;
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (_hung)
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			}

			return await _answer!.ReadAsync(buffer, cancellationToken);
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		ValueTask IAsyncDisposable.DisposeAsync()
		{
			// A hung one is gone when the test says so.
			if (!_hung)
			{
				End();
			}

			return ValueTask.CompletedTask;
		}
	}
}
