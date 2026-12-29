#nullable enable

using System.Formats.Tar;
using System.Security.Cryptography;

namespace GoldBull.Berth.Tests;

/// <summary>
/// Copies what a runtime can lose or change on the way into a new and into a running container. <c>wslc cp -</c> asks for
/// the length of its input when it starts.
/// </summary>
[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
public sealed class CopyArchiveTest : IAsyncLifetime
{
	private const uint Owner = 1000;

	// More than one write of the library puts into a pipe.
	private readonly byte[] _content = RandomNumberGenerator.GetBytes(200_000);

	private readonly IContainer _container;

	public CopyArchiveTest()
		=> _container = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.Build();

	// A plain name, one inside and one outside the code page of a western Windows host, and a path longer than a tar
	// header takes. Each is copied on its own, so that one does not hide another.
	public static TheoryData<string> Kinds => new("plain", "latin", "japanese", "long");

	public async ValueTask InitializeAsync()
		=> await _container.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

	public ValueTask DisposeAsync() => _container.DisposeAsync();

	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task CopiesBeforeTheStart(string kind)
	{
		string name = NameOf(kind);

#pragma warning disable CS0618 // The test covers the obsolete member.
		await using IContainer container = new ContainerBuilder(CommonImages.Alpine)
#pragma warning restore CS0618
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithResourceMapping(_content, FilePath.Of("/before/" + name), Owner, Owner, Unix.FileMode755)
			.Build();

		await container.StartAsync(TestContext.Current.CancellationToken);

		await AssertFilesAsync(container, "/before", [name]);
	}

	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task CopiesIntoARunningContainer(string kind)
	{
		string name = NameOf(kind);

		await _container.CopyAsync(_content, "/after/" + name, Owner, Owner, Unix.FileMode755, TestContext.Current.CancellationToken);

		await AssertFilesAsync(_container, "/after", [name]);
	}

	[Fact]
	public async Task CopiesIntoOneContainerAtTheSameTime()
	{
		string[] names = [.. Enumerable.Range(0, 16).Select(static index => index.ToString("D2", CultureInfo.InvariantCulture))];

		await Task.WhenAll(names.Select(name => _container.CopyAsync(_content, "/together/" + name, Owner, Owner, Unix.FileMode755, TestContext.Current.CancellationToken)));

		await AssertFilesAsync(_container, "/together", names);
	}

	// In MiB.
	[Theory]
	[InlineData(16)]
	[InlineData(100)]
	public async Task CopiesALargeFile(int size)
	{
		byte[] content = RandomNumberGenerator.GetBytes(size * 1024 * 1024);

		await _container.CopyAsync(content, "/large/file", ct: TestContext.Current.CancellationToken);

		ExecResult result = await _container.ExecAsync(["sha256sum", "/large/file"], TestContext.Current.CancellationToken);

		Assert.Equal($"{Convert.ToHexStringLower(SHA256.HashData(content))}  /large/file", result.Stdout.Trim());
	}

	// The library reads a linked file of a host folder like any other one.
	[Fact]
	public async Task CopiesTheTargetOfASymbolicLinkOnTheHost()
	{
		DirectoryInfo folder = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D")));
		await File.WriteAllBytesAsync(Path.Combine(folder.FullName, "file"), _content, TestContext.Current.CancellationToken);
		_ = File.CreateSymbolicLink(Path.Combine(folder.FullName, "link"), "file");

		await _container.CopyAsync(folder, "/host", Owner, Owner, Unix.FileMode755, TestContext.Current.CancellationToken);

		await AssertFilesAsync(_container, "/host", ["file", "link"]);
	}

	[Fact]
	public async Task CopiesASymbolicLinkOfAnArchiveAsALink()
	{
		using MemoryStream archive = new();

		TarWriter writer = new(archive, TarEntryFormat.Pax, leaveOpen: true);
		await using (writer.ConfigureAwait(true))
		{
			await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.SymbolicLink, "tmp/link") { LinkName = "target" }, TestContext.Current.CancellationToken);
		}

		archive.Position = 0;
		await RuntimeProvider.Get(null).Containers.CopyToAsync(_container.Id, "/", archive, TestContext.Current.CancellationToken);

		ExecResult result = await _container.ExecAsync(["readlink", "/tmp/link"], TestContext.Current.CancellationToken);

		Assert.Equal("target", result.Stdout.Trim());
	}

	[Fact]
	public async Task CopiesAnEmptyHostFolder()
	{
		DirectoryInfo folder = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D")));

		Exception? failure = await Record.ExceptionAsync(() => _container.CopyAsync(folder, "/empty", ct: TestContext.Current.CancellationToken));

		Assert.Null(failure);
	}

	private static string NameOf(string kind) => kind switch
	{
		"plain" => "plain",
		"latin" => "z\u00fcrich \u00e9",
		"japanese" => "\u65e5\u672c",
		"long" => new string('d', 90) + "/" + new string('e', 90) + "/" + new string('f', 90),
		_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
	};

	// One command reads the owners, modes and contents, so that no name goes through an argument of it.
	private async Task AssertFilesAsync(IContainer container, string folder, IReadOnlyList<string> names)
	{
		ExecResult result = await container.ExecAsync(
			["sh", "-c", $"find {folder} -type f -exec stat -c '%u:%g %a %n' {{}} + && find {folder} -type f -exec sha256sum {{}} +"],
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		string hash = Convert.ToHexStringLower(SHA256.HashData(_content));
		IEnumerable<string> expected = names.SelectMany(name => new[] { $"{Owner}:{Owner} 755 {folder}/{name}", $"{hash}  {folder}/{name}" });

		Assert.Equal(expected.Order(StringComparer.Ordinal), result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
	}
}
