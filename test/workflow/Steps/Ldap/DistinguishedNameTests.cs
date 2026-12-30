// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>Containment is judged by components: a text suffix lets a crafted name escape.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DistinguishedNameTests
{
	private const string BASE = "ou=people,dc=example,dc=com";

	[Theory]
	[InlineData("ou=people,dc=example,dc=com")]
	[InlineData("cn=ann,ou=people,dc=example,dc=com")]
	[InlineData("CN=ann, OU=People , DC=example,DC=COM")]
	[InlineData("cn=ann+sn=lee,ou=x,ou=people,dc=example,dc=com")]
	[InlineData("cn=a\\,b,ou=people,dc=example,dc=com")]
	[InlineData("cn=a,ou=p\\65ople,dc=example,dc=com")]
	public void ANameBelowTheBase_IsWithinIt(string name)
		=> Assert.True(DistinguishedName.Parse(name).IsWithin(DistinguishedName.Parse(BASE)));

	[Theory]
	// The escaped comma is part of one value, so the text ends like the base and the name does not
	[InlineData("cn=x\\,ou=people,dc=example,dc=com")]
	[InlineData("cn=x\\2Cou=people,dc=example,dc=com")]
	[InlineData("ou=otherpeople,dc=example,dc=com")]
	[InlineData("dc=example,dc=com")]
	[InlineData("cn=a,ou=people,dc=example,dc=com,dc=evil")]
	[InlineData("cn=a,ou=people+cn=b,dc=example,dc=com")]
	[InlineData("cn=a,ou=people\\ ,dc=example,dc=com")]
	// A long s upper cases to S in .NET; a directory takes it for another letter
	[InlineData("cn=a,ou=people,dc=example,dc=com\\ ")]
	public void ANameOutsideTheBase_IsNotWithinIt(string name)
		=> Assert.False(DistinguishedName.Parse(name).IsWithin(DistinguishedName.Parse(BASE)));

	[Fact]
	public void LettersOutsideAscii_AreNotFolded()
		=> Assert.False(DistinguishedName.Parse("ou=\u017F,dc=x").Matches(DistinguishedName.Parse("ou=S,dc=x")));

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("people")]
	[InlineData("cn=a,")]
	[InlineData(",cn=a")]
	[InlineData("cn=a;dc=x")]
	[InlineData("cn=a<b,dc=x")]
	[InlineData("cn=\"a\",dc=x")]
	[InlineData("cn=a\\")]
	[InlineData("cn=a\\q")]
	[InlineData("cn=#0401,dc=x")]
	[InlineData("2.5.4.3=a,dc=x")]
	[InlineData("c n=a,dc=x")]
	[InlineData("=a,dc=x")]
	[InlineData("cn=,dc=x")]
	[InlineData("<GUID=4f1c>")]
	[InlineData("cn=a\0b,dc=x")]
	[InlineData("cn=\\ff,dc=x")]
	public void AHostileOrMalformedName_IsRefused(string name)
		=> Assert.Throws<FormatException>(() => DistinguishedName.Parse(name));

	[Theory]
	[InlineData("cn=a\\,b,dc=x", "cn=a\\,b,dc=x")]
	[InlineData("CN = a , DC=x", "CN=a,DC=x")]
	[InlineData("cn=\\ a\\ ,dc=x", "cn=\\ a\\ ,dc=x")]
	[InlineData("cn=\\#a\\+\\;\\<\\>\\\"\\\\b=c,dc=x", "cn=\\#a\\+\\;\\<\\>\\\"\\\\b=c,dc=x")]
	[InlineData("cn=a\\0Ab,dc=x", "cn=a\\0Ab,dc=x")]
	[InlineData("cn=J\\C3\\BCrgen+sn=b,dc=x", "cn=Jürgen+sn=b,dc=x")]
	public void TheName_IsWrittenAgainFromItsParts_SoThatTheServerReadsWhatWasJudged(string name, string expected)
		=> Assert.Equal(expected, DistinguishedName.Parse(name).ToString());
}
