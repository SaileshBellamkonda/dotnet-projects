// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Registry;

/// <summary>
/// The ordered, named list a registry is made of: preference order, replacing, removing, refused names and the
/// separation of instances.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class SshRegistryListTests
{
	private static SshRegistryList<ISshCipherAlgorithm> NewList() => new(static cipher => cipher.Name);

	[Fact]
	[Trait("Case", "TC-FEAT-026")]
	public void Insert_AtTheFront_MakesTheItemTheMostPreferred()
	{
		SshRegistryList<ISshCipherAlgorithm> list = NewList();
		list.Add(new FakeCipher("one@example.com"));

		list.Insert(0, new FakeCipher("two@example.com"));

		Assert.Equal(["two@example.com", "one@example.com"], list.Names);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-004")]
	public void Add_ANameTheListHas_IsRefusedAndKeepsTheFirstItem()
	{
		SshRegistryList<ISshCipherAlgorithm> list = NewList();
		FakeCipher first = new("one@example.com");
		list.Add(first);

		Assert.Throws<ArgumentException>(() => list.Add(new FakeCipher("one@example.com")));

		Assert.Same(first, Assert.Single(list));
	}

	[Theory]
	[Trait("Case", "TC-FEAT-005")]
	[InlineData("")]
	[InlineData("a,b")]
	[InlineData("a b")]
	[InlineData("a@b@c")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public void Add_AnInvalidName_IsRefused(string name)
	{
		SshRegistryList<ISshCipherAlgorithm> list = NewList();

		Assert.Throws<ArgumentException>(() => list.Add(new FakeCipher(name)));

		Assert.Empty(list);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-010")]
	public void Replace_AnItemOfTheSameName_KeepsItsPlace()
	{
		SshRegistryList<ISshCipherAlgorithm> list = NewList();
		list.Add(new FakeCipher("one@example.com"));
		list.Add(new FakeCipher("two@example.com"));
		FakeCipher replacement = new("one@example.com");

		bool replaced = list.Replace(replacement);

		Assert.True(replaced);
		Assert.Same(replacement, list[0]);
		Assert.Equal(2, list.Count);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-006")]
	public void Remove_AnItem_TakesItAndItsNameOut()
	{
		SshRegistryList<ISshCipherAlgorithm> list = NewList();
		list.Add(new FakeCipher("one@example.com"));

		bool removed = list.Remove("one@example.com");

		Assert.True(removed);
		Assert.False(list.TryGet("one@example.com", out _));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-024")]
	public void Add_ToOneRegistry_DoesNotChangeAnother()
	{
		SshRegistry one = new();
		SshRegistry other = new();

		one.Ciphers.Add(new FakeCipher("one@example.com"));

		Assert.Equal(["one@example.com"], one.Ciphers.Names);
		Assert.Empty(other.Ciphers);
	}
}
