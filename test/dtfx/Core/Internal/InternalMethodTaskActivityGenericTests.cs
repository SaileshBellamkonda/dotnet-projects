// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Tests of generic activity methods whose parameters are typed with a type argument, which the activity must bind against the closed method.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InternalMethodTaskActivityGenericTests
{
	private const string DATE_SHAPED = "2026-01-01T10:00:00+05:30";

	/// <summary>
	/// Verifies that a parameter typed with the type argument is bound to a string.
	/// </summary>
	[Fact]
	public async Task RunAsync_ParameterTypedWithTheTypeArgument_BindsAString()
	{
		// Act
		(SampleActivities fixture, string result) = await ActivityRunner.RunAsync(
			nameof(SampleActivities.TakesTypeArgument),
			ActivityRunner.GenericInput([typeof(string)], "abc"));

		// Assert
		Assert.Equal("\"String\"", result);
		Assert.Equal("abc", Assert.IsType<string>(fixture.Received));
	}

	/// <summary>
	/// Verifies that a parameter typed with the type argument is bound to a data transfer object.
	/// </summary>
	[Fact]
	public async Task RunAsync_ParameterTypedWithTheTypeArgument_BindsADto()
	{
		// Act
		(SampleActivities fixture, string result) = await ActivityRunner.RunAsync(
			nameof(SampleActivities.TakesTypeArgument),
			ActivityRunner.GenericInput([typeof(TicketRecord)], new TicketRecord { Number = "INC0000001", ShortDescription = "printer" }));

		// Assert
		Assert.Equal("\"TicketRecord\"", result);
		TicketRecord record = Assert.IsType<TicketRecord>(fixture.Received);
		Assert.Equal("INC0000001", record.Number);
		Assert.Equal("printer", record.ShortDescription);
	}

	/// <summary>
	/// Verifies that a parameter typed with the type argument is bound to a string dictionary.
	/// </summary>
	[Fact]
	public async Task RunAsync_ParameterTypedWithTheTypeArgument_BindsAStringDictionary()
	{
		// Act
		(SampleActivities fixture, string result) = await ActivityRunner.RunAsync(
			nameof(SampleActivities.TakesTypeArgument),
			ActivityRunner.GenericInput([typeof(Dictionary<string, string>)], new Dictionary<string, string> { ["state"] = "closed", ["note"] = "dup" }));

		// Assert
		Assert.Equal("\"Dictionary`2\"", result);
		Dictionary<string, string> received = Assert.IsType<Dictionary<string, string>>(fixture.Received);
		Assert.Equal("closed", received["state"]);
		Assert.Equal("dup", received["note"]);
	}

	/// <summary>
	/// Verifies a method shaped like the ServiceNow create activity: the request type argument types the record parameter, the response type argument types the result, and the optional trailing parameters and the cancellation token are filled in.
	/// </summary>
	[Fact]
	public async Task RunAsync_RequestAndResponseTypeArguments_BindsTheRecordAndSerializesTheResponse()
	{
		// Arrange
		SampleActivities fixture = new();
		string input = ActivityRunner.GenericInput(
			[typeof(TicketRecord), typeof(CreatedTicket)],
			"incident",
			new TicketRecord { Number = "INC0000002", ShortDescription = "vpn", OpenedAt = DATE_SHAPED },
			null,
			"v2");

		// Act
		string result = await ActivityRunner.RunAsync(ActivityRunner.Create(fixture, nameof(SampleActivities.CreateRecord)), input);

		// Assert
		TicketRecord received = Assert.IsType<TicketRecord>(fixture.Received);
		Assert.Equal("INC0000002", received.Number);
		Assert.Equal(DATE_SHAPED, received.OpenedAt);
		CreatedTicket created = Assert.IsType<CreatedTicket>(Newtonsoft.Json.JsonConvert.DeserializeObject<CreatedTicket>(result));
		Assert.Equal("INC0000002", created.Number);
		Assert.Equal("vpn", created.ShortDescription);
	}

	/// <summary>
	/// Verifies that a date-shaped string bound to a parameter typed with the type argument keeps its exact text.
	/// </summary>
	[Fact]
	public async Task RunAsync_DateShapedStringForTheTypeArgument_StaysVerbatim()
	{
		// Act
		(SampleActivities fixture, _) = await ActivityRunner.RunAsync(
			nameof(SampleActivities.TakesTypeArgument),
			ActivityRunner.GenericInput([typeof(string)], DATE_SHAPED));

		// Assert
		Assert.Equal(DATE_SHAPED, Assert.IsType<string>(fixture.Received));
	}

	/// <summary>
	/// Verifies that one activity instance can run again with other type arguments and binds each run against its own closed method.
	/// </summary>
	[Fact]
	public async Task RunAsync_SameInstanceWithOtherTypeArguments_BindsEachRunToItsOwnTypes()
	{
		// Arrange
		InternalMethodTaskActivity activity = ActivityRunner.Create(new SampleActivities(), nameof(SampleActivities.EchoTyped));
		Guid id = Guid.Parse("11111111-2222-3333-4444-555555555555");

		// Act
		string first = await ActivityRunner.RunAsync(activity, ActivityRunner.GenericInput([typeof(int)], 42));
		string second = await ActivityRunner.RunAsync(activity, ActivityRunner.GenericInput([typeof(string)], "text"));
		string third = await ActivityRunner.RunAsync(activity, ActivityRunner.GenericInput([typeof(Guid)], id));

		// Assert
		Assert.Equal("\"Int32:42\"", first);
		Assert.Equal("\"String:text\"", second);
		Assert.Equal($"\"Guid:{id}\"", third);
	}

	/// <summary>
	/// Verifies that a type name that does not resolve fails the run and names it.
	/// </summary>
	[Fact]
	public async Task RunAsync_UnresolvableTypeName_FailsAndNamesIt()
	{
		InternalMethodTaskActivity activity = ActivityRunner.Create(new SampleActivities(), nameof(SampleActivities.EchoTyped));

		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
			() => ActivityRunner.RunAsync(activity, """[["Not.A.Real.Type, Nowhere"],["x"]]"""));

		Assert.Equal("The generic type argument 'Not.A.Real.Type, Nowhere' could not be resolved from the input.", thrown.Message);
	}

	/// <summary>
	/// Verifies that sixteen runs on the same activity instance at the same time, each with its own type argument, do not see each other's types or values.
	/// </summary>
	[Fact]
	public async Task RunAsync_ManyRunsOnOneInstanceInParallel_DoNotCrossTalk()
	{
		// Arrange
		InternalMethodTaskActivity activity = ActivityRunner.Create(new SampleActivities(), nameof(SampleActivities.EchoTyped));
		(Type Type, object Value)[] cases =
		[
			(typeof(int), 7),
			(typeof(string), "seven"),
			(typeof(Guid), Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee")),
			(typeof(long), 77L)
		];

		// Act
		string[] results = await Task.WhenAll(Enumerable.Range(0, 16).Select(async i =>
		{
			await Task.Yield();
			(Type type, object value) = cases[i % cases.Length];
			return await ActivityRunner.RunAsync(activity, ActivityRunner.GenericInput([type], value));
		}));

		// Assert
		for (int i = 0; i < results.Length; i++)
		{
			(Type type, object value) = cases[i % cases.Length];
			Assert.Equal($"\"{type.Name}:{value}\"", results[i]);
		}
	}

	/// <summary>
	/// Verifies that binding does not change the activity: the closed method is not kept, so the instance still holds the open definition afterwards.
	/// </summary>
	[Fact]
	public void Bind_ForAGenericMethod_ReturnsTheClosedMethodAndLeavesTheInstanceUnchanged()
	{
		// Arrange
		InternalMethodTaskActivity activity = ActivityRunner.Create(new SampleActivities(), nameof(SampleActivities.TakesTypeArgument));

		// Act
		(MethodInfo method, object?[] parameters) = activity.Bind(ActivityRunner.NewContext(), ActivityRunner.GenericInput([typeof(string)], "abc"));
		(MethodInfo again, _) = activity.Bind(ActivityRunner.NewContext(), ActivityRunner.GenericInput([typeof(int)], 5));

		// Assert
		Assert.False(method.ContainsGenericParameters);
		Assert.Equal(typeof(string), Assert.Single(method.GetGenericArguments()));
		Assert.Equal("abc", Assert.IsType<string>(Assert.Single(parameters)));
		Assert.Equal(typeof(int), Assert.Single(again.GetGenericArguments()));
	}
}
