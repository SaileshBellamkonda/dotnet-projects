// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Internal;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Verifies the encoded query and the names that <see cref="ServiceNowTicketQueryBuilder"/> puts into a ServiceNow request.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTicketQueryBuilderTests
{
	private const string SYS_ID = "0123456789abcdef0123456789ABCDEF";

	private const string GROUP = "assignment_group.name=Service Desk";

	private const string ORDER = "^ORDERBYsys_created_on^ORDERBYsys_id";

	#region Group clause

	/// <summary>
	/// Verifies that a 32-character hexadecimal value selects the group by its sys_id.
	/// </summary>
	[Fact]
	public void BuildGroupClause_WithASysId_ComparesTheReferenceField()
	{
		// Act and Assert
		Assert.Equal($"assignment_group={SYS_ID}", ServiceNowTicketQueryBuilder.BuildGroupClause(SYS_ID));
	}

	/// <summary>
	/// Verifies that a name selects the group through the dot-walked name field, and that a caret in the name is escaped.
	/// </summary>
	/// <param name="name">The group name.</param>
	/// <param name="expected">The expected condition.</param>
	[Theory]
	[InlineData("Service Desk", "assignment_group.name=Service Desk")]
	[InlineData("Ops^Team", "assignment_group.name=Ops^^Team")]
	[InlineData("0123456789abcdef0123456789ABCDE", "assignment_group.name=0123456789abcdef0123456789ABCDE")]
	[InlineData("0123456789abcdef0123456789ABCDEFF", "assignment_group.name=0123456789abcdef0123456789ABCDEFF")]
	[InlineData("0123456789abcdef0123456789ABCDEG", "assignment_group.name=0123456789abcdef0123456789ABCDEG")]
	public void BuildGroupClause_WithAName_UsesTheDotWalkedNameField(string name, string expected)
	{
		// Act and Assert
		Assert.Equal(expected, ServiceNowTicketQueryBuilder.BuildGroupClause(name));
	}

	/// <summary>
	/// Verifies that a blank group is rejected.
	/// </summary>
	/// <param name="group">The blank group.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void BuildGroupClause_WithABlankGroup_Throws(string group)
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(() => ServiceNowTicketQueryBuilder.BuildGroupClause(group));
	}

	/// <summary>
	/// Verifies the caret escape.
	/// </summary>
	[Fact]
	public void EscapeValue_DoublesEveryCaret()
	{
		// Act and Assert
		Assert.Equal("a^^b^^^^c", ServiceNowTicketQueryBuilder.EscapeValue("a^b^^c"));
	}

	#endregion

	#region Ordering

	/// <summary>
	/// Verifies that without a filter the query is the group condition and the ordering with its tie-break.
	/// </summary>
	/// <param name="filter">A filter that holds no condition.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("ORDERBYnumber")]
	[InlineData("^ORDERBYDESCpriority^ORDERBYnumber")]
	public void Build_WithoutAFilterCondition_IsTheGroupAndTheOrdering(string? filter)
	{
		// Act and Assert
		Assert.Equal($"{GROUP}{ORDER}", ServiceNowTicketQueryBuilder.Build("Service Desk", filter, "sys_created_on", orderDescending: false));
	}

	/// <summary>
	/// Verifies that a descending order uses ORDERBYDESC for the field and keeps the tie-break ascending.
	/// </summary>
	[Fact]
	public void Build_Descending_UsesOrderByDescAndAnAscendingTieBreak()
	{
		// Act and Assert
		Assert.Equal($"{GROUP}^ORDERBYDESCsys_created_on^ORDERBYsys_id", ServiceNowTicketQueryBuilder.Build("Service Desk", null, "sys_created_on", orderDescending: true));
	}

	/// <summary>
	/// Verifies that ordering by sys_id does not repeat it as the tie-break.
	/// </summary>
	[Fact]
	public void Build_OrderedBySysId_AddsNoSecondTieBreak()
	{
		// Act and Assert
		Assert.Equal($"{GROUP}^ORDERBYsys_id", ServiceNowTicketQueryBuilder.Build("Service Desk", null, "sys_id", orderDescending: false));
	}

	/// <summary>
	/// Verifies that a caller's ORDERBY is replaced by the run's own ordering, wherever it stands in the filter.
	/// </summary>
	[Fact]
	public void Build_RemovesTheCallersOrderBy()
	{
		// Act and Assert
		Assert.Equal($"{GROUP}^active=true^priority=1{ORDER}", ServiceNowTicketQueryBuilder.Build("Service Desk", "ORDERBYDESCnumber^active=true^ORDERBYpriority^priority=1", "sys_created_on", orderDescending: false));
	}

	/// <summary>
	/// Verifies that a dot-walked order field is accepted and an unsafe one is rejected.
	/// </summary>
	/// <param name="orderBy">The order field.</param>
	/// <param name="valid">Whether it is acceptable.</param>
	[Theory]
	[InlineData("opened_by.name", true)]
	[InlineData("a^ORDERBYb", false)]
	[InlineData("a b", false)]
	[InlineData("", false)]
	public void Build_ChecksTheOrderField(string orderBy, bool valid)
	{
		// Act
		Exception? failure = Record.Exception(() => ServiceNowTicketQueryBuilder.Build("Service Desk", null, orderBy, orderDescending: false));

		// Assert
		if (valid)
		{
			Assert.Null(failure);
		}
		else
		{
			Assert.IsAssignableFrom<ArgumentException>(failure);
		}
	}

	#endregion

	#region Filter

	/// <summary>
	/// Verifies that the filter's conditions follow the group condition in their original order, ORs included.
	/// </summary>
	/// <param name="filter">The filter.</param>
	/// <param name="expectedMiddle">The expected text between the group condition and the ordering.</param>
	[Theory]
	[InlineData("active=true", "^active=true")]
	[InlineData("priority=1^ORpriority=2", "^priority=1^ORpriority=2")]
	[InlineData("active=true^priority=1^ORpriority=2", "^active=true^priority=1^ORpriority=2")]
	public void Build_PutsTheGroupInFrontOfTheFilter(string filter, string expectedMiddle)
	{
		// Act and Assert
		Assert.Equal($"{GROUP}{expectedMiddle}{ORDER}", ServiceNowTicketQueryBuilder.Build("Service Desk", filter, "sys_created_on", orderDescending: false));
	}

	/// <summary>
	/// Verifies that the group condition is put in front of every NQ segment, so no segment can reach another group.
	/// </summary>
	[Fact]
	public void Build_PrefixesTheGroupToEveryNewQuerySegment()
	{
		// Act
		string query = ServiceNowTicketQueryBuilder.Build("Service Desk", "priority=1^NQstate=2^ORstate=3^NQactive=false", "sys_created_on", orderDescending: false);

		// Assert
		Assert.Equal($"{GROUP}^priority=1^NQ{GROUP}^state=2^ORstate=3^NQ{GROUP}^active=false{ORDER}", query);
	}

	/// <summary>
	/// Verifies that an ORDERBY inside a later NQ segment is removed like any other.
	/// </summary>
	[Fact]
	public void Build_RemovesAnOrderByInsideALaterSegment()
	{
		// Act and Assert
		Assert.Equal($"{GROUP}^a=1^NQ{GROUP}^b=2{ORDER}", ServiceNowTicketQueryBuilder.Build("Service Desk", "a=1^NQb=2^ORDERBYx", "sys_created_on", orderDescending: false));
	}

	/// <summary>
	/// Verifies that a filter whose first condition of a segment is an OR is refused: <c>^OR</c> joins the condition in front of it, which would be the group condition, and widen the group.
	/// </summary>
	/// <param name="filter">The filter.</param>
	[Theory]
	[InlineData("ORcaller_id=jane")]
	[InlineData("ORcaller_id=jane^active=true")]
	[InlineData("a=1^NQORb=2")]
	public void Build_WithAnORThatStartsASegment_Throws(string filter)
	{
		// Act and Assert
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ServiceNowTicketQueryBuilder.Build("Service Desk", filter, "sys_created_on", orderDescending: false));
		Assert.Contains("OR", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an OR after the first condition of a segment is still allowed: it joins two of the caller's own conditions.
	/// </summary>
	[Fact]
	public void Build_WithAnORAfterTheFirstCondition_KeepsIt()
	{
		// Act
		string query = ServiceNowTicketQueryBuilder.Build("Service Desk", "a=1^ORb=2", "sys_created_on", orderDescending: false);

		// Assert
		Assert.Equal($"{GROUP}^a=1^ORb=2{ORDER}", query);
	}

	/// <summary>
	/// Verifies that a doubled caret inside a value is kept as it is and never read as a separator, an NQ or an ORDERBY.
	/// </summary>
	/// <param name="filter">The filter.</param>
	/// <param name="expectedMiddle">The expected text between the group condition and the ordering.</param>
	[Theory]
	[InlineData("short_description=a^^b", "^short_description=a^^b")]
	[InlineData("short_description=x^^ORDERBYy^active=true", "^short_description=x^^ORDERBYy^active=true")]
	[InlineData("short_description=x^^NQy", "^short_description=x^^NQy")]
	public void Build_KeepsAnEscapedCaretInsideItsValue(string filter, string expectedMiddle)
	{
		// Act and Assert
		Assert.Equal($"{GROUP}{expectedMiddle}{ORDER}", ServiceNowTicketQueryBuilder.Build("Service Desk", filter, "sys_created_on", orderDescending: false));
	}

	/// <summary>
	/// Verifies that an NQ with nothing after it adds no empty condition.
	/// </summary>
	[Fact]
	public void Build_WithAnEmptyNewQuery_AddsNoEmptyCondition()
	{
		// Act and Assert
		Assert.Equal($"{GROUP}^a=1^NQ{GROUP}^b=2{ORDER}", ServiceNowTicketQueryBuilder.Build("Service Desk", "a=1^NQ^b=2", "sys_created_on", orderDescending: false));
	}

	/// <summary>
	/// Verifies that a sys_id group is used in every segment too.
	/// </summary>
	[Fact]
	public void Build_WithASysIdGroup_UsesTheReferenceConditionInEverySegment()
	{
		// Act and Assert
		Assert.Equal($"assignment_group={SYS_ID}^a=1^NQassignment_group={SYS_ID}^b=2{ORDER}", ServiceNowTicketQueryBuilder.Build(SYS_ID, "a=1^NQb=2", "sys_created_on", orderDescending: false));
	}

	#endregion

	#region Names

	/// <summary>
	/// Verifies which ticket types are accepted as table names.
	/// </summary>
	/// <param name="ticketType">The ticket type.</param>
	/// <param name="valid">Whether it is acceptable.</param>
	[Theory]
	[InlineData("incident", true)]
	[InlineData("u_custom_ticket2", true)]
	[InlineData("Incident", false)]
	[InlineData("inc/../x", false)]
	[InlineData("1abc", false)]
	[InlineData("a b", false)]
	[InlineData("a?b=c", false)]
	[InlineData("", false)]
	public void RequireTableName_AcceptsOnlyTableNames(string ticketType, bool valid)
	{
		// Act
		Exception? failure = Record.Exception(() => ServiceNowTicketQueryBuilder.RequireTableName(ticketType));

		// Assert
		if (valid)
		{
			Assert.Null(failure);
		}
		else
		{
			Assert.IsAssignableFrom<ArgumentException>(failure);
		}
	}

	/// <summary>
	/// Verifies which values are accepted as field names, dot-walked names included.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="valid">Whether it is acceptable.</param>
	[Theory]
	[InlineData("number", true)]
	[InlineData("cmdb_ci.name", true)]
	[InlineData("a.b.c", true)]
	[InlineData("a,b", false)]
	[InlineData("a..b", false)]
	[InlineData(".a", false)]
	[InlineData("a.", false)]
	[InlineData("x^y", false)]
	[InlineData("x y", false)]
	[InlineData("", false)]
	public void RequireFieldName_AcceptsOnlyFieldNames(string field, bool valid)
	{
		// Act
		Exception? failure = Record.Exception(() => ServiceNowTicketQueryBuilder.RequireFieldName(field, nameof(field)));

		// Assert
		if (valid)
		{
			Assert.Null(failure);
		}
		else
		{
			Assert.IsAssignableFrom<ArgumentException>(failure);
		}
	}

	/// <summary>
	/// Verifies the sys_id test.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="expected">Whether it is a sys_id.</param>
	[Theory]
	[InlineData("0123456789abcdef0123456789ABCDEF", true)]
	[InlineData("0123456789abcdef0123456789ABCDE", false)]
	[InlineData("0123456789abcdef0123456789ABCDEFF", false)]
	[InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz", false)]
	[InlineData("", false)]
	[InlineData(null, false)]
	public void IsSysId_RecognisesThirtyTwoHexCharacters(string? value, bool expected)
	{
		// Act and Assert
		Assert.Equal(expected, ServiceNowTicketQueryBuilder.IsSysId(value));
	}

	#endregion
}
