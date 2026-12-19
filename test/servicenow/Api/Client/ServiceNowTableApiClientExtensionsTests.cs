// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Api.Client.TestFixtures;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Tests the field-name helpers of <see cref="ServiceNowTableApiClientExtensions"/>: what they cache, for whom and in what form.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTableApiClientExtensionsTests
{
	private const string CLIENT_NAME = "sn";
	private const string TABLE_KEY = "sn-table";

	private static ScriptedStep Row(params string[] fields) => ScriptedStep.Json("""{"result":[{""" + string.Join(",", fields.Select(static field => $"\"{field}\":\"x\"")) + """}]}""");

	private static ServiceProvider Build(ScriptedHttpMessageHandler handler)
		=> RetryTestHost.Build(CLIENT_NAME, handler, services => services.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME));

	/// <summary>
	/// Verifies that the cache belongs to the client: two clients, which may talk to two ServiceNow instances, each read the fields of a table of the same name from their own instance.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAlternateAsync_ForTwoClients_ReadsTheFieldsFromEachOwnInstance()
	{
		// Arrange
		using ScriptedHttpMessageHandler firstHandler = new(Row("short_description", "number"));
		using ScriptedHttpMessageHandler secondHandler = new(Row("u_custom"));
		using ServiceProvider first = Build(firstHandler);
		using ServiceProvider second = Build(secondHandler);
		IServiceNowTableApiClient firstClient = first.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);
		IServiceNowTableApiClient secondClient = second.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		IEnumerable<string> firstFields = await firstClient.GetFieldsNamesAlternateAsync("incident", TestContext.Current.CancellationToken);
		IEnumerable<string> secondFields = await secondClient.GetFieldsNamesAlternateAsync("incident", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["short_description", "number"], firstFields);
		Assert.Equal(["u_custom"], secondFields);
		Assert.Equal(1, secondHandler.CallCount);
	}

	/// <summary>
	/// Verifies that the same client answers a repeated call from its cache, without a second request.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAlternateAsync_ForTheSameClient_IsServedFromTheCacheTheSecondTime()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Row("number"), Row("changed"));
		using ServiceProvider provider = Build(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		IEnumerable<string> first = await client.GetFieldsNamesAlternateAsync("incident", TestContext.Current.CancellationToken);
		IEnumerable<string> second = await client.GetFieldsNamesAlternateAsync("INCIDENT", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["number"], first);
		Assert.Same(first, second);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies that the two approaches do not share a cache entry: the dictionary approach on a client that already ran the one-row approach reads the dictionary, not the first answer.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAsync_AfterTheAlternateApproachOnTheSameClient_ReadsTheDictionary()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(
			Row("row_only"),
			ScriptedStep.Json("""{"result":[{"sys_id":"abc"}]}"""),
			ScriptedStep.Json("""{"result":{"name":"incident","super_class":""}}"""),
			ScriptedStep.Json("""{"result":[{"element":"number"},{"element":"state"}]}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		IEnumerable<string> fromRow = await client.GetFieldsNamesAlternateAsync("incident", TestContext.Current.CancellationToken);
		IEnumerable<string> fromDictionary = await client.GetFieldsNamesAsync("incident", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["row_only"], fromRow);
		Assert.Equal(["number", "state"], fromDictionary);
	}

	/// <summary>
	/// Verifies that the cached list cannot be changed by a caller, which would change the answer of every later call.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAlternateAsync_ReturnsAListTheCallerCannotChange()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Row("number"));
		using ServiceProvider provider = Build(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		IEnumerable<string> fields = await client.GetFieldsNamesAlternateAsync("incident", TestContext.Current.CancellationToken);

		// Assert
		ICollection<string> collection = Assert.IsAssignableFrom<ICollection<string>>(fields);
		Assert.True(collection.IsReadOnly);
		Assert.Throws<NotSupportedException>(() => collection.Add("injected"));
	}

	/// <summary>
	/// Verifies that the dictionary approach collects the fields of the parent tables too, and answers the same client from its cache the second time.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAsync_ForATableWithAParent_CollectsBothOnce()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(
			ScriptedStep.Json("""{"result":[{"sys_id":"child"}]}"""),
			ScriptedStep.Json("""{"result":{"name":"incident","super_class":"parent"}}"""),
			ScriptedStep.Json("""{"result":[{"element":"severity"},{"element":""}]}"""),
			ScriptedStep.Json("""{"result":{"name":"task","super_class":""}}"""),
			ScriptedStep.Json("""{"result":[{"element":"number"}]}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		IEnumerable<string> first = await client.GetFieldsNamesAsync("incident", TestContext.Current.CancellationToken);
		IEnumerable<string> second = await client.GetFieldsNamesAsync("incident", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["severity", "number"], first);
		Assert.Same(first, second);
		Assert.Equal(5, handler.CallCount);
	}

	/// <summary>
	/// Verifies that the one-row approach fails when the table gives no row, or a row without a named field.
	/// </summary>
	/// <param name="body">The answer of the instance.</param>
	[Theory]
	[InlineData("""{"result":[]}""")]
	[InlineData("""{"result":[{}]}""")]
	public async Task GetFieldsNamesAlternateAsync_WithoutAFieldToRead_Throws(string body)
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(body));
		using ServiceProvider provider = Build(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act and Assert
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => client.GetFieldsNamesAlternateAsync("incident", TestContext.Current.CancellationToken));
		Assert.Contains("'incident'", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the dictionary approach fails for a table that the instance does not know.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAsync_ForAnUnknownTable_Throws()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json("""{"result":[]}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act and Assert
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => client.GetFieldsNamesAsync("u_unknown", TestContext.Current.CancellationToken));
		Assert.Contains("'u_unknown'", exception.Message, StringComparison.Ordinal);
	}
}
