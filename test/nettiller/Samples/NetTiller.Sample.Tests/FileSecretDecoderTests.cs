// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The file decoder of the sample, on its own: the scheme, the one final line break it removes, the names it refuses without reading anything, a missing file, a symbolic link, a failure that must not quote the path, and
/// cancellation. Every file lives in a directory of the test, beside files outside it that a refused name would reach.
/// </summary>
public sealed class FileSecretDecoderTests : IDisposable
{
	private const string PASSWORD = "hunter2-test";

	private const string NAME = "device-password-fake";

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

	private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nettiller-sample-secrets-");

	private readonly string _directory;

	/// <summary>Initializes a new instance of the <see cref="FileSecretDecoderTests"/> class and creates the directory of the secrets.</summary>
	public FileSecretDecoderTests()
	{
		_directory = Path.Combine(_root.FullName, "secrets");
		_ = Directory.CreateDirectory(_directory);
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		try
		{
			_root.Delete(recursive: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			_ = ex;
		}
	}

	private string Write(string path, string text) => WriteBytes(path, _utf8.GetBytes(text));

	private string WriteBytes(string path, byte[] bytes)
	{
		string full = Path.Combine(_root.FullName, path);
		_ = Directory.CreateDirectory(Path.GetDirectoryName(full)!);
		File.WriteAllBytes(full, bytes);
		return full;
	}

	private static string InDirectory(string name) => Path.Combine("secrets", name);

	private FileSecretDecoder Decoder() => new(_directory);

	private static void CreateLinkOrSkip(string link, string target)
	{
		try
		{
			_ = File.CreateSymbolicLink(link, target);
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
		{
			Assert.Skip($"Symbolic links cannot be created here: {ex.GetType().Name}.");
		}
	}

	[Fact]
	public void Scheme_IsFile()
	{
		FileSecretDecoder decoder = Decoder();

		Assert.Equal("file", decoder.Scheme);
		Assert.Equal(FileSecretDecoder.SCHEME_NAME, decoder.Scheme);
	}

	[Fact]
	public async Task DecodeAsync_ForAFileOfTheDirectory_ReturnsItsText()
	{
		_ = Write(InDirectory(NAME), PASSWORD);

		string? decoded = await Decoder().DecodeAsync(NAME, Ct);

		Assert.Equal(PASSWORD, decoded);
	}

	[Theory]
	[InlineData("hunter2-test\n", "hunter2-test")]
	[InlineData("hunter2-test\r\n", "hunter2-test")]
	[InlineData("hunter2-test\n\n", "hunter2-test\n")]
	[InlineData("hunter2-test\r\n\r\n", "hunter2-test\r\n")]
	[InlineData("hunter2-test\n\r\n", "hunter2-test\n")]
	[InlineData("hunter2-test\r", "hunter2-test\r")]
	[InlineData("hunter2-test\n\r", "hunter2-test\n\r")]
	[InlineData("line one\nline two\n", "line one\nline two")]
	[InlineData(" hunter2-test \n", " hunter2-test ")]
	[InlineData("hunter2-test ", "hunter2-test ")]
	public async Task DecodeAsync_RemovesExactlyOneFinalLineBreak(string content, string expected)
	{
		_ = Write(InDirectory(NAME), content);

		string? decoded = await Decoder().DecodeAsync(NAME, Ct);

		Assert.Equal(expected, decoded);
	}

	[Fact]
	public async Task DecodeAsync_ReadsUtf8_AndSkipsAByteOrderMark()
	{
		const string TEXT = "pässwörd-日本";
		_ = Write(InDirectory("plain-fake"), TEXT + "\n");
		_ = WriteBytes(InDirectory("marked-fake"), [.. Encoding.UTF8.GetPreamble(), .. _utf8.GetBytes(TEXT)]);

		string? plain = await Decoder().DecodeAsync("plain-fake", Ct);
		string? marked = await Decoder().DecodeAsync("marked-fake", Ct);

		Assert.Equal(TEXT, plain);
		Assert.Equal(TEXT, marked);
	}

	[Fact]
	public async Task DecodeAsync_ForAFileThatIsNotUtf8_Throws_WithFixedTextAndNoInnerException()
	{
		_ = WriteBytes(InDirectory(NAME), [0x68, 0x75, 0xFF, 0xFE, 0x32]);

		IOException failure = await Assert.ThrowsAsync<IOException>(async () => await Decoder().DecodeAsync(NAME, Ct));

		Assert.Equal(FileSecretDecoder.READ_FAILED_MESSAGE, failure.Message);
		Assert.Null(failure.InnerException);
	}

	[Theory]
	[InlineData("")]
	[InlineData("\n")]
	[InlineData("\r\n")]
	public async Task DecodeAsync_ForAFileWithNothingBesidesALineBreak_ReturnsNull(string content)
	{
		_ = Write(InDirectory(NAME), content);

		string? decoded = await Decoder().DecodeAsync(NAME, Ct);

		Assert.Null(decoded);
	}

	[Fact]
	public async Task DecodeAsync_ForAMissingFile_ReturnsNull()
	{
		_ = Write(InDirectory("another-fake"), PASSWORD);

		string? decoded = await Decoder().DecodeAsync(NAME, Ct);

		Assert.Null(decoded);
	}

	[Fact]
	public async Task DecodeAsync_WhenTheDirectoryDoesNotExist_ReturnsNull()
	{
		FileSecretDecoder decoder = new(Path.Combine(_root.FullName, "no-such-directory"));

		string? decoded = await decoder.DecodeAsync(NAME, Ct);

		Assert.Null(decoded);
	}

	[Theory]
	[InlineData("")]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("../outside-fake")]
	[InlineData("..\\outside-fake")]
	[InlineData("./device-password-fake")]
	[InlineData("sub/inner-fake")]
	[InlineData("sub\\inner-fake")]
	[InlineData("/outside-fake")]
	[InlineData("\\outside-fake")]
	[InlineData("device-password-fake/")]
	[InlineData("device\0password-fake")]
	[InlineData("device\npassword-fake")]
	[InlineData("device\tpassword-fake")]
	public async Task DecodeAsync_ForAnythingButTheNameOfAFileOfTheDirectory_ReturnsNull_AndReadsNothing(string reference)
	{
		_ = Write(InDirectory(NAME), PASSWORD);
		_ = Write("outside-fake", "outside-test");
		_ = Write(InDirectory(Path.Combine("sub", "inner-fake")), "inner-test");

		string? decoded = await Decoder().DecodeAsync(reference, Ct);

		Assert.Null(decoded);
	}

	[Fact]
	public async Task DecodeAsync_ForARootedPath_ReturnsNull_EvenForAFileOfTheDirectory()
	{
		string absolute = Write(InDirectory(NAME), PASSWORD);
		string outside = Write("outside-fake", "outside-test");

		string? inside = await Decoder().DecodeAsync(absolute, Ct);
		string? beside = await Decoder().DecodeAsync(outside, Ct);

		Assert.True(Path.IsPathRooted(absolute));
		Assert.Null(inside);
		Assert.Null(beside);
	}

	[Fact]
	public async Task DecodeAsync_ForANameWithAnInvalidFileNameCharacter_ReturnsNull_AndNeverThrows()
	{
		_ = Write(InDirectory(NAME), PASSWORD);
		FileSecretDecoder decoder = Decoder();

		foreach (char invalid in Path.GetInvalidFileNameChars())
		{
			string? decoded = await decoder.DecodeAsync($"device{invalid}password-fake", Ct);

			Assert.Null(decoded);
		}
	}

	[Fact]
	public async Task DecodeAsync_ForASymbolicLink_ReturnsNull_WhereverItPoints()
	{
		string outside = Write("outside-fake", "outside-test");
		string inside = Write(InDirectory(NAME), PASSWORD);
		CreateLinkOrSkip(Path.Combine(_directory, "link-out-fake"), outside);
		CreateLinkOrSkip(Path.Combine(_directory, "link-in-fake"), inside);
		FileSecretDecoder decoder = Decoder();

		string? throughOut = await decoder.DecodeAsync("link-out-fake", Ct);
		string? throughIn = await decoder.DecodeAsync("link-in-fake", Ct);
		string? direct = await decoder.DecodeAsync(NAME, Ct);

		Assert.Null(throughOut);
		Assert.Null(throughIn);
		Assert.Equal(PASSWORD, direct);
	}

	[Fact]
	public async Task DecodeAsync_ForADirectoryNamedLikeTheReference_Throws_WithFixedTextThatQuotesNothing()
	{
		_ = Directory.CreateDirectory(Path.Combine(_directory, NAME));

		IOException failure = await Assert.ThrowsAsync<IOException>(async () => await Decoder().DecodeAsync(NAME, Ct));

		Assert.Equal(FileSecretDecoder.READ_FAILED_MESSAGE, failure.Message);
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain(NAME, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(_root.Name, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task DecodeAsync_WithACanceledToken_Throws_EvenForAFileThatExists()
	{
		_ = Write(InDirectory(NAME), PASSWORD);
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Decoder().DecodeAsync(NAME, canceled.Token));
	}

	[Fact]
	public async Task DecodeAsync_WithANullReference_Throws()
	{
		FileSecretDecoder decoder = Decoder();

		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await decoder.DecodeAsync(null!, Ct));
	}

	[Fact]
	public async Task DecodeAsync_CalledByManyCallersAtOnce_AnswersEachOfThem()
	{
		_ = Write(InDirectory(NAME), PASSWORD + "\r\n");
		FileSecretDecoder decoder = Decoder();

		string?[] decoded = await Task.WhenAll(Enumerable.Range(0, 32).Select(async _ => await Task.Run(async () => await decoder.DecodeAsync(NAME, Ct), Ct)));

		Assert.All(decoded, static value => Assert.Equal(PASSWORD, value));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void Constructor_WithoutADirectory_Throws(string? directory) =>
		_ = Assert.ThrowsAny<ArgumentException>(() => new FileSecretDecoder(directory!));
}
