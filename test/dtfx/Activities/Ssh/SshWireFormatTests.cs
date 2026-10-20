// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Wire-format tests for every SSH and SFTP activity DTO: each type is serialized with the converter that writes the orchestration history and
/// compared with a committed golden file, and the golden file is read back into the type the way a replay of a stored history entry would.
/// </summary>
/// <remarks>
/// <para>
/// Each sample sets every member to a non-default value, including the init-only ones, so that renaming, retyping or dropping any member changes the JSON
/// and fails the test. A changed golden file is a wire-format change and needs a new DTO version rather than an edited file.
/// </para>
/// <para>
/// The samples are not necessarily valid requests (an upload request that carries both a local path and inline content, for instance): the activities
/// validate that, and these tests only pin the shape of the JSON.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshWireFormatTests
{
	private const string HOST = "ssh.example.com";
	private const int PORT = 2222;
	private const string REMOTE_PATH = "/opt/app/config.json";
	private const string LOCAL_PATH = "/var/lib/deploy/config.json";
	private const string CONTENT_BASE64 = "eyJlbmFibGVkIjp0cnVlfQ==";
	private const string SHA256_HEX = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
	private const SshRequestOptions ALL_OPTIONS = SshRequestOptions.SkipOutput | SshRequestOptions.OnErrorReturnOutput | SshRequestOptions.OnNonZeroExitRaiseException;

	private static SshConnectionOverrideV1 CreateOverride() => new(HOST, PORT);

	private static SshCommandRequestV1 CreateCommandRequest() => new("systemctl restart nginx", CreateOverride())
	{
		Options = ALL_OPTIONS,
		CommandTimeout = TimeSpan.FromMinutes(2),
	};

	private static SshCommandResultV1 CreateCommandResult() => new(
		"systemctl is-active nginx",
		3,
		Output: "inactive\n",
		Error: "Unit nginx.service could not be found.\n",
		ExitSignal: "TERM",
		OutputTruncated: true,
		ErrorTruncated: true,
		Duration: TimeSpan.FromMilliseconds(1500));

	private static SshScriptRequestV1 CreateScriptRequest() => new(["systemctl is-active nginx", "systemctl is-active postgresql"], CreateOverride())
	{
		Options = ALL_OPTIONS,
		CommandTimeout = TimeSpan.FromSeconds(30),
		ContinueOnError = true,
	};

	private static SshScriptResultV1 CreateScriptResult() => new(
		[
			new SshCommandResultV1("systemctl is-active nginx", 0, Output: "active\n", Duration: TimeSpan.FromMilliseconds(120)),
			new SshCommandResultV1("systemctl is-active postgresql", 3, Output: "inactive\n", Error: "failed\n", ExitSignal: "TERM", OutputTruncated: true, ErrorTruncated: true, Duration: TimeSpan.FromMilliseconds(340)),
		],
		LastExitStatus: 3,
		Completed: false,
		Duration: TimeSpan.FromSeconds(3));

	private static SshConnectivityResultV1 CreateConnectivityResult() => new(
		Connected: false,
		Host: HOST,
		Port: PORT,
		ServerVersion: "SSH-2.0-OpenSSH_9.6",
		HostKeyName: "ssh-ed25519",
		HostKeyFingerprintSha256: "dGhpcyBpcyBub3QgYSByZWFsIGZpbmdlcnByaW50",
		Error: "Permission denied (publickey).",
		Duration: TimeSpan.FromMilliseconds(80));

	private static SftpUploadRequestV1 CreateUploadRequest() => new(REMOTE_PATH, LOCAL_PATH, CONTENT_BASE64, Overwrite: false, Connection: CreateOverride())
	{
		CreateRemoteDirectory = true,
		ComputeSha256 = true,
	};

	private static SftpDownloadRequestV1 CreateDownloadRequest() => new(REMOTE_PATH, LOCAL_PATH, ReturnInlineContent: true, Connection: CreateOverride())
	{
		Overwrite = false,
		ComputeSha256 = true,
	};

	private static SftpTransferResultV1 CreateTransferResult() => new(
		REMOTE_PATH,
		LOCAL_PATH,
		ByteCount: 4096,
		Sha256: SHA256_HEX,
		ContentBase64: CONTENT_BASE64,
		Duration: TimeSpan.FromSeconds(1));

	#region Golden files

	/// <summary>
	/// Verifies that <see cref="SshConnectionOverrideV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SshConnectionOverrideV1_Serialized_MatchesGolden()
	{
		// Arrange
		SshConnectionOverrideV1 sample = CreateOverride();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SshConnectionOverrideV1));
	}

	/// <summary>
	/// Verifies that the flag names of <see cref="SshRequestOptions"/> stay unchanged, since the enum travels inside the request DTOs as the text of its flag names.
	/// </summary>
	[Fact]
	public void SshRequestOptions_AllFlags_MatchesGolden()
	{
		// Arrange
		SshRequestOptions sample = ALL_OPTIONS;

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SshRequestOptions));
	}

	/// <summary>
	/// Verifies that <see cref="SshCommandRequestV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SshCommandRequestV1_Serialized_MatchesGolden()
	{
		// Arrange
		SshCommandRequestV1 sample = CreateCommandRequest();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SshCommandRequestV1));
	}

	/// <summary>
	/// Verifies that <see cref="SshCommandResultV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SshCommandResultV1_Serialized_MatchesGolden()
	{
		// Arrange
		SshCommandResultV1 sample = CreateCommandResult();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SshCommandResultV1));
	}

	/// <summary>
	/// Verifies that <see cref="SshScriptRequestV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SshScriptRequestV1_Serialized_MatchesGolden()
	{
		// Arrange
		SshScriptRequestV1 sample = CreateScriptRequest();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SshScriptRequestV1));
	}

	/// <summary>
	/// Verifies that <see cref="SshScriptResultV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SshScriptResultV1_Serialized_MatchesGolden()
	{
		// Arrange
		SshScriptResultV1 sample = CreateScriptResult();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SshScriptResultV1));
	}

	/// <summary>
	/// Verifies that <see cref="SshConnectivityRequestV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SshConnectivityRequestV1_Serialized_MatchesGolden()
	{
		// Arrange
		SshConnectivityRequestV1 sample = new(CreateOverride());

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SshConnectivityRequestV1));
	}

	/// <summary>
	/// Verifies that <see cref="SshConnectivityResultV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SshConnectivityResultV1_Serialized_MatchesGolden()
	{
		// Arrange
		SshConnectivityResultV1 sample = CreateConnectivityResult();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SshConnectivityResultV1));
	}

	/// <summary>
	/// Verifies that <see cref="SftpUploadRequestV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SftpUploadRequestV1_Serialized_MatchesGolden()
	{
		// Arrange
		SftpUploadRequestV1 sample = CreateUploadRequest();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SftpUploadRequestV1));
	}

	/// <summary>
	/// Verifies that <see cref="SftpDownloadRequestV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SftpDownloadRequestV1_Serialized_MatchesGolden()
	{
		// Arrange
		SftpDownloadRequestV1 sample = CreateDownloadRequest();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SftpDownloadRequestV1));
	}

	/// <summary>
	/// Verifies that <see cref="SftpTransferResultV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void SftpTransferResultV1_Serialized_MatchesGolden()
	{
		// Arrange
		SftpTransferResultV1 sample = CreateTransferResult();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(SftpTransferResultV1));
	}

	#endregion

	#region Replay of stored history entries

	/// <summary>
	/// Verifies that a stored <see cref="SshConnectionOverrideV1"/> still deserializes with its host and port.
	/// </summary>
	[Fact]
	public void SshConnectionOverrideV1_StoredEntry_Deserializes()
	{
		// Act
		SshConnectionOverrideV1 stored = WireGolden.ReadGolden<SshConnectionOverrideV1>(nameof(SshConnectionOverrideV1));

		// Assert
		Assert.Equal(CreateOverride(), stored);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SshRequestOptions"/> value still deserializes into the same combination of flags.
	/// </summary>
	[Fact]
	public void SshRequestOptions_StoredEntry_Deserializes()
	{
		// Act
		SshRequestOptions stored = WireGolden.ReadGolden<SshRequestOptions>(nameof(SshRequestOptions));

		// Assert
		Assert.Equal(ALL_OPTIONS, stored);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SshCommandRequestV1"/> still deserializes, including its init-only options and timeout.
	/// </summary>
	[Fact]
	public void SshCommandRequestV1_StoredEntry_Deserializes()
	{
		// Act
		SshCommandRequestV1 stored = WireGolden.ReadGolden<SshCommandRequestV1>(nameof(SshCommandRequestV1));

		// Assert
		SshCommandRequestV1 expected = CreateCommandRequest();
		Assert.Equal(expected.Command, stored.Command);
		Assert.Equal(expected.Connection, stored.Connection);
		Assert.Equal(expected.Options, stored.Options);
		Assert.Equal(expected.CommandTimeout, stored.CommandTimeout);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SshCommandResultV1"/> still deserializes with its exit status, captured output and truncation flags.
	/// </summary>
	[Fact]
	public void SshCommandResultV1_StoredEntry_Deserializes()
	{
		// Act
		SshCommandResultV1 stored = WireGolden.ReadGolden<SshCommandResultV1>(nameof(SshCommandResultV1));

		// Assert
		Assert.Equivalent(CreateCommandResult(), stored, strict: true);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SshScriptRequestV1"/> still deserializes, including its command list and init-only members.
	/// </summary>
	[Fact]
	public void SshScriptRequestV1_StoredEntry_Deserializes()
	{
		// Act
		SshScriptRequestV1 stored = WireGolden.ReadGolden<SshScriptRequestV1>(nameof(SshScriptRequestV1));

		// Assert
		SshScriptRequestV1 expected = CreateScriptRequest();
		Assert.Equal(expected.Commands, stored.Commands);
		Assert.Equal(expected.Connection, stored.Connection);
		Assert.Equal(expected.Options, stored.Options);
		Assert.Equal(expected.CommandTimeout, stored.CommandTimeout);
		Assert.True(stored.ContinueOnError);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SshScriptResultV1"/> still deserializes with its nested per-command results.
	/// </summary>
	[Fact]
	public void SshScriptResultV1_StoredEntry_Deserializes()
	{
		// Act
		SshScriptResultV1 stored = WireGolden.ReadGolden<SshScriptResultV1>(nameof(SshScriptResultV1));

		// Assert
		Assert.Equivalent(CreateScriptResult(), stored, strict: true);
		Assert.False(stored.Completed);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SshConnectivityRequestV1"/> still deserializes with its connection override.
	/// </summary>
	[Fact]
	public void SshConnectivityRequestV1_StoredEntry_Deserializes()
	{
		// Act
		SshConnectivityRequestV1 stored = WireGolden.ReadGolden<SshConnectivityRequestV1>(nameof(SshConnectivityRequestV1));

		// Assert
		Assert.Equal(CreateOverride(), stored.Connection);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SshConnectivityResultV1"/> still deserializes with the probe outcome and host key details.
	/// </summary>
	[Fact]
	public void SshConnectivityResultV1_StoredEntry_Deserializes()
	{
		// Act
		SshConnectivityResultV1 stored = WireGolden.ReadGolden<SshConnectivityResultV1>(nameof(SshConnectivityResultV1));

		// Assert
		Assert.Equivalent(CreateConnectivityResult(), stored, strict: true);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SftpUploadRequestV1"/> still deserializes, including its init-only members.
	/// </summary>
	[Fact]
	public void SftpUploadRequestV1_StoredEntry_Deserializes()
	{
		// Act
		SftpUploadRequestV1 stored = WireGolden.ReadGolden<SftpUploadRequestV1>(nameof(SftpUploadRequestV1));

		// Assert
		Assert.Equivalent(CreateUploadRequest(), stored, strict: true);
		Assert.False(stored.Overwrite);
		Assert.True(stored.CreateRemoteDirectory);
		Assert.True(stored.ComputeSha256);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SftpDownloadRequestV1"/> keeps an explicit <c>Overwrite = false</c> instead of falling back to the constructor default.
	/// </summary>
	[Fact]
	public void SftpDownloadRequestV1_StoredEntry_KeepsOverwriteFalse()
	{
		// Act
		SftpDownloadRequestV1 stored = WireGolden.ReadGolden<SftpDownloadRequestV1>(nameof(SftpDownloadRequestV1));

		// Assert
		Assert.Equivalent(CreateDownloadRequest(), stored, strict: true);
		Assert.False(stored.Overwrite);
		Assert.True(stored.ComputeSha256);
		Assert.True(stored.ReturnInlineContent);
	}

	/// <summary>
	/// Verifies that a stored <see cref="SftpTransferResultV1"/> still deserializes with its byte count, hash and inline content.
	/// </summary>
	[Fact]
	public void SftpTransferResultV1_StoredEntry_Deserializes()
	{
		// Act
		SftpTransferResultV1 stored = WireGolden.ReadGolden<SftpTransferResultV1>(nameof(SftpTransferResultV1));

		// Assert
		Assert.Equivalent(CreateTransferResult(), stored, strict: true);
	}

	#endregion

	/// <summary>
	/// Verifies the numeric value of each flag. The history stores the flag names, but the activity tests the flags bitwise and code may persist the raw number, so the numbers are part of the contract too.
	/// </summary>
	/// <param name="option">The flag.</param>
	/// <param name="value">Its stored number.</param>
	[Theory]
	[InlineData(SshRequestOptions.None, 0)]
	[InlineData(SshRequestOptions.SkipOutput, 2)]
	[InlineData(SshRequestOptions.OnErrorReturnOutput, 4)]
	[InlineData(SshRequestOptions.OnNonZeroExitRaiseException, 8)]
	public void SshRequestOptions_EachFlag_HasItsStoredNumber(SshRequestOptions option, int value)
	{
		// Act
		int actual = (int)option;

		// Assert
		Assert.Equal(value, actual);
	}
}
