// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>The filter is read and written again, so that each attribute is known and each value is escaped.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LdapFilterTests
{
	[Theory]
	[InlineData("*", "\\2a")]
	[InlineData("a)(uid=*", "a\\29\\28uid=\\2a")]
	[InlineData("x\\y", "x\\5cy")]
	[InlineData("n\0l", "n\\00l")]
	[InlineData("Jürgen", "Jürgen")]
	public void Escape_FollowsRfc4515(string value, string expected) => Assert.Equal(expected, LdapFilter.Escape(value));

	[Theory]
	[InlineData("(cn={0})", "(cn=\\2a\\29)")]
	[InlineData("(&(cn={0})(|(sn=a*b)(!(mail=*))))", "(&(cn=\\2a\\29)(|(sn=a*b)(!(mail=*))))")]
	[InlineData("(cn=pre{0}*)", "(cn=pre\\2a\\29*)")]
	[InlineData("(cn;lang-de>={0})", "(cn;lang-de>=\\2a\\29)")]
	[InlineData("(cn~=a\\28{0})", "(cn~=a\\28\\2a\\29)")]
	public void Build_PutsEscapedValuesInPlace(string template, string expected)
		=> Assert.Equal(expected, LdapFilter.Build(template, ["*)"]).Filter);

	[Fact]
	public void Build_NamesEveryAttributeByItsBaseName()
		=> Assert.Equal(["cn", "userPassword", "sn"], LdapFilter.Build("(&(cn=a)(|(userPassword;binary=*)(!(sn<=b))))", []).Attributes);

	[Theory]
	[InlineData("")]
	[InlineData("cn=a")]
	[InlineData("(cn=a")]
	[InlineData("(cn=a))")]
	[InlineData("(cn=a)(sn=b)")]
	[InlineData("(cn=a(b)")]
	[InlineData("(&)")]
	[InlineData("(!(cn=a)(sn=b))")]
	// Extensible matches name no attribute or another rule
	[InlineData("(cn:dn:=a)")]
	[InlineData("(:1.2.840.113556.1.4.1941:=cn=a)")]
	[InlineData("(member:1.2.840.113556.1.4.1941:=cn=a)")]
	[InlineData("(2.5.4.35=a)")]
	[InlineData("(=a)")]
	[InlineData("({0}=a)")]
	[InlineData("(cn=a\\zz)")]
	[InlineData("(cn={1})")]
	[InlineData("(cn=a)\0")]
	public void AFilterThatCannotBeJudged_IsRefused(string template)
		=> Assert.Throws<FormatException>(() => LdapFilter.Build(template, ["v"]));

	[Fact]
	public void AValueThatNoPlaceholderTakes_IsRefused() => Assert.Throws<FormatException>(() => LdapFilter.Build("(cn=a)", ["lost"]));

	[Fact]
	public void ADeeplyNestedFilter_IsRefused()
		=> Assert.Throws<FormatException>(() => LdapFilter.Build(string.Concat(Enumerable.Repeat("(!", 100)) + "(cn=a)" + new string(')', 100), []));
}
