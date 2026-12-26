// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Files;

/// <summary>Read-only roots: they admit a read, and a write is judged on the resolved target.</summary>
public sealed partial class ConfinedPathResolverTests
{
	/// <summary>Verifies that a read-only root admits a read and refuses a write.</summary>
	[Fact]
	public void Resolve_InReadOnlyRoot_ReadsButDoesNotWrite()
	{
		string path = Path.Combine(_readOnly, "file.txt");

		Assert.Equal(path, WithReference().Resolve(path, ConfinedPathIntent.Read));
		AssertRefused(WithReference(), path, ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
		AssertRefused(WithReference(), _readOnly, ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
	}

	/// <summary>Verifies that read-only roots alone admit reads, and that a path elsewhere stays outside.</summary>
	[Fact]
	public void Resolve_OnlyReadOnlyRoots_AdmitsNoWrite()
	{
		ConfinedPathResolver resolver = new([], [_readOnly]);
		string path = Path.Combine(_readOnly, "file.txt");

		Assert.Equal(path, resolver.Resolve(path, ConfinedPathIntent.Read));
		AssertRefused(resolver, path, ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
		AssertRefused(resolver, Path.Combine(_outside, "file.txt"), ConfinedPathIntent.Write, ConfinedPathReason.OutsideRoots);
	}

	/// <summary>Verifies that a read-only directory inside a writable root stays read-only.</summary>
	[Fact]
	public void Resolve_ReadOnlyRootInsideAllowedRoot_RefusesTheWrite()
	{
		string kept = Path.Combine(_root, "kept");
		ConfinedPathResolver resolver = new([_root], [kept]);

		AssertRefused(resolver, Path.Combine(kept, "file.txt"), ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
		Assert.Equal(Path.Combine(_root, "other"), resolver.Resolve(Path.Combine(_root, "other"), ConfinedPathIntent.Write));
	}

	/// <summary>
	/// Verifies that another case does not get around a read-only root. Some file systems ignore case on every platform, so the
	/// refusing comparison does too.
	/// </summary>
	[Fact]
	public void Resolve_ReadOnlyRootInAnotherCase_RefusesTheWrite()
	{
		ConfinedPathResolver resolver = new([_root], [Path.Combine(_root, "Kept")]);

		AssertRefused(resolver, Path.Combine(_root, "kept", "file.txt"), ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
	}

	/// <summary>
	/// Verifies that the 8.3 name Windows gives a read-only directory does not get around it. <see cref="Path.GetFullPath(string)"/>
	/// expands such a name there, and this holds it to that.
	/// </summary>
	[Fact]
	public void Resolve_ShortNameOfAReadOnlyRoot_RefusesTheWrite()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "8.3 names are a Windows feature.");
		string kept = Directory.CreateDirectory(Path.Combine(_root, "kept-directory")).FullName;
		string shortName = Path.Combine(_root, "KEPT-D~1");
		Assert.SkipUnless(Directory.Exists(shortName), "The volume creates no 8.3 names.");
		ConfinedPathResolver resolver = new([_root], [kept]);

		AssertRefused(resolver, Path.Combine(shortName, "file.txt"), ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
	}

	/// <summary>Verifies that a name that only looks like an 8.3 name is an ordinary name.</summary>
	[Fact]
	public void Resolve_NameWithATilde_IsAllowed()
	{
		string path = Path.Combine(_root, "report~1.txt");

		Assert.Equal(path, Writable().Resolve(path, ConfinedPathIntent.Write));
	}

	/// <summary>Verifies that a link from a writable root into a read-only one is read but not written.</summary>
	[Fact]
	public void Resolve_LinkFromAllowedIntoReadOnlyRoot_RefusesTheWriteOnly()
	{
		string link = DirectoryLink(Path.Combine(_root, "reference"), _readOnly);
		string path = Path.Combine(link, "file.txt");

		Assert.Equal(Path.Combine(_readOnly, "file.txt"), WithReference().Resolve(path, ConfinedPathIntent.Read));
		AssertRefused(WithReference(), path, ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
		AssertRefused(WithReference(), link, ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
	}

	/// <summary>Verifies that the directory behind a read-only root that is a link cannot be written under its own name.</summary>
	[Fact]
	public void Resolve_ReadOnlyRootThatIsALink_ProtectsItsTarget()
	{
		string real = Directory.CreateDirectory(Path.Combine(_root, "real")).FullName;
		string readOnlyLink = DirectoryLink(Path.Combine(_root, "kept"), real);
		ConfinedPathResolver resolver = new([_root], [readOnlyLink]);

		AssertRefused(resolver, Path.Combine(real, "file.txt"), ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
		AssertRefused(resolver, Path.Combine(readOnlyLink, "file.txt"), ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
	}

	/// <summary>Verifies that a writable root reached through a link does not open a read-only directory below it.</summary>
	[Fact]
	public void Resolve_AllowedRootThatIsALink_KeepsTheReadOnlyRootBehindIt()
	{
		string kept = Directory.CreateDirectory(Path.Combine(_root, "kept")).FullName;
		string alias = DirectoryLink(Path.Combine(_base, "alias"), _root);
		ConfinedPathResolver resolver = new([alias], [kept]);

		AssertRefused(resolver, Path.Combine(alias, "kept", "file.txt"), ConfinedPathIntent.Write, ConfinedPathReason.ReadOnlyRoot);
	}

	/// <summary>Verifies that a link into a read-only root can itself be removed from a writable root.</summary>
	[Fact]
	public void Resolve_UnfollowedLinkIntoReadOnlyRoot_CanBeWritten()
	{
		string link = DirectoryLink(Path.Combine(_root, "reference"), _readOnly);

		Assert.Equal(link, WithReference().Resolve(link, ConfinedPathIntent.Write, followLastSegment: false));
	}
}
