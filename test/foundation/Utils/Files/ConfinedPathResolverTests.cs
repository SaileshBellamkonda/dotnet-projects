// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Files;

/// <summary>
/// Tests <see cref="ConfinedPathResolver"/> against a real temporary directory tree. The tree holds a writable directory, a
/// read-only one and one that no resolver is given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ConfinedPathResolverTests : IDisposable
{
	private readonly string _base = Directory.CreateTempSubdirectory("confined-path-").FullName;
	private readonly string _root;
	private readonly string _readOnly;
	private readonly string _outside;

	/// <summary>Initializes a new instance of the <see cref="ConfinedPathResolverTests"/> class.</summary>
	public ConfinedPathResolverTests()
	{
		_root = Directory.CreateDirectory(Path.Combine(_base, "root")).FullName;
		_readOnly = Directory.CreateDirectory(Path.Combine(_base, "reference")).FullName;
		_outside = Directory.CreateDirectory(Path.Combine(_base, "outside")).FullName;
	}

	/// <summary>Verifies that a resolver without any root refuses every path, whatever the intent.</summary>
	/// <param name="intent">The intent.</param>
	[Theory]
	[InlineData(ConfinedPathIntent.Read)]
	[InlineData(ConfinedPathIntent.Write)]
	public void Resolve_NoRoots_RefusesEveryPath(ConfinedPathIntent intent)
	{
		string path = Path.Combine(_root, "file.txt");

		AssertRefused(new ConfinedPathResolver([]), path, intent, ConfinedPathReason.NoRoots);
		AssertRefused(new ConfinedPathResolver([], []), path, intent, ConfinedPathReason.NoRoots);
	}

	/// <summary>Verifies that a relative path is refused before it is made absolute.</summary>
	[Fact]
	public void Resolve_RelativePath_IsRefused()
	{
		ConfinedPathException exception = AssertRefused(Writable(), "relative/file.txt", ConfinedPathIntent.Read, ConfinedPathReason.NotAbsolute);

		Assert.Equal("relative/file.txt", exception.Component);
	}

	/// <summary>Verifies that a path inside a root comes back in its canonical form.</summary>
	[Fact]
	public void Resolve_InsideRoot_ReturnsCanonicalPath()
	{
		string path = Path.Combine(_root, "sub", "..", "new", "file.txt");

		Assert.Equal(Path.Combine(_root, "new", "file.txt"), Writable().Resolve(path, ConfinedPathIntent.Write));
	}

	/// <summary>Verifies that the root itself is admitted.</summary>
	[Fact]
	public void Resolve_TheRootItself_IsAllowed()
	{
		Assert.Equal(_root, Writable().Resolve(_root, ConfinedPathIntent.Write));
	}

	/// <summary>Verifies that <c>..</c> cannot leave the root.</summary>
	[Fact]
	public void Resolve_DotDotEscape_IsRefused()
	{
		string path = Path.Combine(_root, "..", "outside", "file.txt");

		ConfinedPathException exception = AssertRefused(Writable(), path, ConfinedPathIntent.Read, ConfinedPathReason.OutsideRoots);

		Assert.Equal(Path.Combine(_outside, "file.txt"), exception.Component);
	}

	/// <summary>Verifies that a directory whose name only starts with the name of a root is not inside it.</summary>
	[Fact]
	public void Resolve_SiblingSharingRootPrefix_IsRefused()
	{
		string path = Path.Combine(_root + "-sibling", "file.txt");

		AssertRefused(Writable(), path, ConfinedPathIntent.Read, ConfinedPathReason.OutsideRoots);
	}

	/// <summary>Verifies that a file link to a place outside the roots is refused.</summary>
	[Fact]
	public void Resolve_FileLinkOutOfRoot_IsRefused()
	{
		string target = Path.Combine(_outside, "secret.txt");
		File.WriteAllText(target, "secret");
		string link = FileLink(Path.Combine(_root, "link.txt"), target);

		ConfinedPathException exception = AssertRefused(Writable(), link, ConfinedPathIntent.Read, ConfinedPathReason.OutsideRoots);

		Assert.Equal(target, exception.Component);
	}

	/// <summary>Verifies that a directory link to a place outside the roots is refused for what lies below it.</summary>
	[Fact]
	public void Resolve_DirectoryLinkOutOfRoot_IsRefused()
	{
		string link = DirectoryLink(Path.Combine(_root, "link"), _outside);

		AssertRefused(Writable(), Path.Combine(link, "file.txt"), ConfinedPathIntent.Write, ConfinedPathReason.OutsideRoots);
	}

	/// <summary>Verifies that a link whose target does not exist yet is judged on that target.</summary>
	[Fact]
	public void Resolve_DanglingLinkOutOfRoot_IsRefused()
	{
		string link = FileLink(Path.Combine(_root, "dangling"), Path.Combine(_outside, "not-there"));

		AssertRefused(Writable(), link, ConfinedPathIntent.Write, ConfinedPathReason.OutsideRoots);
	}

	/// <summary>Verifies that a relative link target is resolved from the directory of the link.</summary>
	[Fact]
	public void Resolve_RelativeLinkOutOfRoot_IsRefused()
	{
		string link = DirectoryLink(Path.Combine(_root, "up"), Path.Combine("..", "outside"));

		AssertRefused(Writable(), Path.Combine(link, "file.txt"), ConfinedPathIntent.Read, ConfinedPathReason.OutsideRoots);
	}

	/// <summary>Verifies that a link that stays inside the root is followed to its target.</summary>
	[Fact]
	public void Resolve_LinkWithinRoot_ReturnsTheTarget()
	{
		string real = Directory.CreateDirectory(Path.Combine(_root, "real")).FullName;
		string alias = DirectoryLink(Path.Combine(_root, "alias"), real);

		Assert.Equal(Path.Combine(real, "file.txt"), Writable().Resolve(Path.Combine(alias, "file.txt"), ConfinedPathIntent.Write));
	}

	/// <summary>Verifies that a link that leads back to itself ends in a refusal and not in a loop.</summary>
	[Fact]
	public void Resolve_LinkLoop_IsRefused()
	{
		string link = Path.Combine(_root, "loop");
		FileLink(link, link);

		ConfinedPathException exception = AssertRefused(Writable(), link, ConfinedPathIntent.Read, ConfinedPathReason.TooManyLinks);

		Assert.Equal(link, exception.Component);
	}

	/// <summary>Verifies that a last link left unfollowed comes back as the link, so a delete removes the link and not its target.</summary>
	[Fact]
	public void Resolve_UnfollowedLastLink_ReturnsTheLink()
	{
		string link = DirectoryLink(Path.Combine(_root, "link"), _outside);

		Assert.Equal(link, Writable().Resolve(link, ConfinedPathIntent.Write, followLastSegment: false));
	}

	/// <summary>Verifies that a trailing separator does not make the operating system follow an unfollowed link.</summary>
	[Fact]
	public void Resolve_UnfollowedLastLinkWithTrailingSeparator_ReturnsTheLinkWithoutIt()
	{
		string link = DirectoryLink(Path.Combine(_root, "link"), _outside);

		Assert.Equal(link, Writable().Resolve(link + Path.DirectorySeparatorChar, ConfinedPathIntent.Write, followLastSegment: false));
	}

	/// <summary>Verifies that only the last segment stays unfollowed: a link above it is still followed and checked.</summary>
	[Fact]
	public void Resolve_UnfollowedLastSegmentBelowALinkOutOfRoot_IsRefused()
	{
		string link = DirectoryLink(Path.Combine(_root, "link"), _outside);

		AssertRefused(Writable(), Path.Combine(link, "file.txt"), ConfinedPathIntent.Write, ConfinedPathReason.OutsideRoots, followLastSegment: false);
	}

	/// <summary>
	/// Verifies that a read cannot leave the last link unfollowed: it would hand back a link that was not checked, and
	/// whoever reads the returned path follows it.
	/// </summary>
	[Fact]
	public void Resolve_ReadWithoutFollowingTheLastSegment_Throws()
	{
		string path = Path.Combine(_root, "file.txt");

		ArgumentException exception = Assert.Throws<ArgumentException>(() => Writable().Resolve(path, ConfinedPathIntent.Read, followLastSegment: false));

		Assert.Equal("followLastSegment", exception.ParamName);
	}

	/// <summary>Verifies that a blank root is a configuration fault.</summary>
	[Fact]
	public void Constructor_BlankRoot_Throws()
	{
		Assert.Throws<ArgumentException>(() => new ConfinedPathResolver([" "]));
		Assert.Throws<ArgumentException>(() => new ConfinedPathResolver([_root], [string.Empty]));
		Assert.Throws<ArgumentNullException>(() => new ConfinedPathResolver(null!));
	}

	/// <summary>Verifies that an intent outside the enumeration does not pass as a read.</summary>
	[Fact]
	public void Resolve_UndefinedIntent_Throws()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => Writable().Resolve(_root, (ConfinedPathIntent)7));
	}

	/// <inheritdoc/>
	public void Dispose() => Directory.Delete(_base, recursive: true);

	private static ConfinedPathException AssertRefused(
		ConfinedPathResolver resolver,
		string path,
		ConfinedPathIntent intent,
		ConfinedPathReason reason,
		bool followLastSegment = true)
	{
		ConfinedPathException exception = Assert.Throws<ConfinedPathException>(() => resolver.Resolve(path, intent, followLastSegment));
		Assert.Equal(reason, exception.Reason);
		return exception;
	}

	private static string FileLink(string link, string target)
	{
		try
		{
			File.CreateSymbolicLink(link, target);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}

		return link;
	}

	private static string DirectoryLink(string link, string target)
	{
		try
		{
			Directory.CreateSymbolicLink(link, target);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}

		return link;
	}

	private ConfinedPathResolver Writable() => new([_root]);

	private ConfinedPathResolver WithReference() => new([_root], [_readOnly]);
}
