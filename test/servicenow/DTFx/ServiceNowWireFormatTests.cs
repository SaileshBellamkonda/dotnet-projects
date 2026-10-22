// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Wire-format tests for the ServiceNow REST DTOs that travel through the orchestration history as activity arguments and results: the Table API query parameters, the Import
/// API response and its result items. Each type is serialized with the converter that writes the history and compared with a committed golden file, and the golden file is read
/// back into the type the way a replay of a stored history entry would.
/// </summary>
/// <remarks>
/// <para>
/// The types are the ones of the standalone ServiceNow client (<c>ServiceNow.Api.Client</c>), which the activity contracts share instead of keeping copies. The golden files are named
/// after the wire contract and were recorded from the copies the contracts used before, so they prove that the client's types write and read the same history entries. Each sample sets
/// every member to a non-default value, so that renaming, retyping or dropping any member changes the JSON and fails the test.
/// </para>
/// <para>
/// The Import API response is also pinned inside the <see cref="ActivityResponse{T}"/> envelope the activity returns, because that envelope is what the history stores.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowWireFormatTests
{
	private const string PARMS_GOLDEN = "ServiceNowParms";
	private const string PARMS_EXTENDED_GOLDEN = "ServiceNowParmsExtended";
	private const string IMPORT_SET_RESPONSE_GOLDEN = "ServiceNowImportSetResponse";
	private const string IMPORT_SET_RESULT_ITEM_GOLDEN = "ServiceNowImportSetResultItem";
	private const string IMPORT_SET_ACTIVITY_RESPONSE_GOLDEN = "ServiceNowImportSetActivityResponse";

	private static ServiceNowParms CreateParms() => new()
	{
		DisplayValuePreference = ServiceNowEnums.DisplayValuePreference.All,
		InputUsesDisplayValue = true,
		ExcludeReferenceLink = true,
		Fields = ["number", "short_description", "state"],
		QueryNoDomain = true,
		View = "list",
	};

	private static ServiceNowParmsExtended CreateParmsExtended() => new()
	{
		DisplayValuePreference = ServiceNowEnums.DisplayValuePreference.All,
		InputUsesDisplayValue = true,
		ExcludeReferenceLink = true,
		Fields = ["number", "short_description", "state"],
		QueryNoDomain = true,
		View = "list",
		QueryString = "active=true^priority<3",
		Limit = 50,
		Offset = 100,
		NoCount = true,
		QueryCategory = "reports",
		SuppressPaginationHeader = true,
	};

	private static ServiceNowImportSetResultItem CreateResultItem(string sysId, string status) => new()
	{
		TransformMap = "Incident import map",
		Table = "incident",
		DisplayName = "number",
		DisplayValue = "INC0010001",
		RecordLink = "https://example.service-now.com/api/now/table/incident/" + sysId,
		Status = status,
		SysId = sysId,
		ErrorMessage = "Field 'caller_id' is mandatory.",
	};

	private static ServiceNowImportSetResponse CreateImportSetResponse()
	{
		ServiceNowImportSetResponse response = new() { ImportSet = "ISET0010001", StagingTable = "u_incident_staging" };
		response.Result.Add(CreateResultItem("0123456789abcdef0123456789abcdef", "inserted"));
		response.Result.Add(CreateResultItem("fedcba9876543210fedcba9876543210", "error"));
		return response;
	}

	private static ActivityResponse<ServiceNowImportSetResponse> CreateImportSetActivityResponse() => new()
	{
		Code = ActivityCode.Success,
		Error = "Partial import.",
		Data = CreateImportSetResponse(),
		AdditionalData = { ["source"] = "nightly-sync" },
	};

	#region Golden files

	/// <summary>
	/// Verifies that <see cref="ServiceNowParms"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void ServiceNowParms_Serialized_MatchesGolden()
	{
		// Arrange
		ServiceNowParms sample = CreateParms();

		// Act & Assert
		WireGolden.AssertMatches(sample, PARMS_GOLDEN);
	}

	/// <summary>
	/// Verifies that <see cref="ServiceNowParmsExtended"/> serializes to its committed golden file, with the members of the base type beside its own.
	/// </summary>
	[Fact]
	public void ServiceNowParmsExtended_Serialized_MatchesGolden()
	{
		// Arrange
		ServiceNowParmsExtended sample = CreateParmsExtended();

		// Act & Assert
		WireGolden.AssertMatches(sample, PARMS_EXTENDED_GOLDEN);
	}

	/// <summary>
	/// Verifies that <see cref="ServiceNowImportSetResultItem"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void ServiceNowImportSetResultItem_Serialized_MatchesGolden()
	{
		// Arrange
		ServiceNowImportSetResultItem sample = CreateResultItem("0123456789abcdef0123456789abcdef", "inserted");

		// Act & Assert
		WireGolden.AssertMatches(sample, IMPORT_SET_RESULT_ITEM_GOLDEN);
	}

	/// <summary>
	/// Verifies that <see cref="ServiceNowImportSetResponse"/> serializes to its committed golden file, with two result items.
	/// </summary>
	[Fact]
	public void ServiceNowImportSetResponse_Serialized_MatchesGolden()
	{
		// Arrange
		ServiceNowImportSetResponse sample = CreateImportSetResponse();

		// Act & Assert
		WireGolden.AssertMatches(sample, IMPORT_SET_RESPONSE_GOLDEN);
	}

	/// <summary>
	/// Verifies that the Import API response serializes to its committed golden file inside the activity response envelope.
	/// </summary>
	[Fact]
	public void ServiceNowImportSetActivityResponse_Serialized_MatchesGolden()
	{
		// Arrange
		ActivityResponse<ServiceNowImportSetResponse> sample = CreateImportSetActivityResponse();

		// Act & Assert
		WireGolden.AssertMatches(sample, IMPORT_SET_ACTIVITY_RESPONSE_GOLDEN);
	}

	#endregion

	#region Replay of stored history entries

	/// <summary>
	/// Verifies that a stored <see cref="ServiceNowParms"/> still deserializes with every member.
	/// </summary>
	[Fact]
	public void ServiceNowParms_StoredEntry_Deserializes()
	{
		// Act
		ServiceNowParms stored = WireGolden.ReadGolden<ServiceNowParms>(PARMS_GOLDEN);

		// Assert
		Assert.Equivalent(CreateParms(), stored, strict: true);
		Assert.Equal(["number", "short_description", "state"], stored.Fields);
		Assert.Equal(ServiceNowEnums.DisplayValuePreference.All, stored.DisplayValuePreference);
	}

	/// <summary>
	/// Verifies that a stored <see cref="ServiceNowParmsExtended"/> still deserializes with the members of the base type and its own, including the query string.
	/// </summary>
	[Fact]
	public void ServiceNowParmsExtended_StoredEntry_Deserializes()
	{
		// Act
		ServiceNowParmsExtended stored = WireGolden.ReadGolden<ServiceNowParmsExtended>(PARMS_EXTENDED_GOLDEN);

		// Assert
		Assert.Equivalent(CreateParmsExtended(), stored, strict: true);
		Assert.Equal("active=true^priority<3", stored.QueryString);
		Assert.Equal((50, 100), (stored.Limit, stored.Offset));
	}

	/// <summary>
	/// Verifies that a stored <see cref="ServiceNowImportSetResultItem"/> still deserializes with every member.
	/// </summary>
	[Fact]
	public void ServiceNowImportSetResultItem_StoredEntry_Deserializes()
	{
		// Act
		ServiceNowImportSetResultItem stored = WireGolden.ReadGolden<ServiceNowImportSetResultItem>(IMPORT_SET_RESULT_ITEM_GOLDEN);

		// Assert
		Assert.Equivalent(CreateResultItem("0123456789abcdef0123456789abcdef", "inserted"), stored, strict: true);
	}

	/// <summary>
	/// Verifies that a stored <see cref="ServiceNowImportSetResponse"/> still deserializes into the read-only result list, with both items in order.
	/// </summary>
	[Fact]
	public void ServiceNowImportSetResponse_StoredEntry_Deserializes()
	{
		// Act
		ServiceNowImportSetResponse stored = WireGolden.ReadGolden<ServiceNowImportSetResponse>(IMPORT_SET_RESPONSE_GOLDEN);

		// Assert
		Assert.Equivalent(CreateImportSetResponse(), stored, strict: true);
		Assert.Equal(["inserted", "error"], stored.Result.Select(static item => item.Status));
	}

	/// <summary>
	/// Verifies that a stored activity response around an <see cref="ServiceNowImportSetResponse"/> still deserializes with its code, error, data and extension data.
	/// </summary>
	[Fact]
	public void ServiceNowImportSetActivityResponse_StoredEntry_Deserializes()
	{
		// Act
		ActivityResponse<ServiceNowImportSetResponse> stored = WireGolden.ReadGolden<ActivityResponse<ServiceNowImportSetResponse>>(IMPORT_SET_ACTIVITY_RESPONSE_GOLDEN);

		// Assert
		Assert.Equivalent(CreateImportSetActivityResponse(), stored, strict: true);
		Assert.Equal(ActivityCode.Success, stored.Code);
		Assert.Equal(2, stored.Data!.Result.Count);
		Assert.Equal("nightly-sync", stored.AdditionalData["source"]);
	}

	#endregion
}
