// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves every operation of <see cref="IOpsRotaPlusDataOperations"/> that takes an identifier refuses an empty one.
/// </summary>
/// <remarks>
/// The data source is never opened, so no container is needed: an operation without the check would try to connect and fail differently.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EmptyIdentifierTests
{
	/// <summary>Gets each identifier parameter of each operation, as the method name and the parameter name.</summary>
	public static TheoryData<string, string> IdentifierParameters
	{
		get
		{
			TheoryData<string, string> data = [];
			foreach (MethodInfo method in typeof(IOpsRotaPlusDataOperations).GetMethods())
			{
				foreach (ParameterInfo parameter in method.GetParameters().Where(static parameter => parameter.ParameterType == typeof(Guid)))
				{
					data.Add(method.Name, parameter.Name!);
				}
			}

			return data;
		}
	}

	[Theory]
	[MemberData(nameof(IdentifierParameters))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryOperation_RefusesAnEmptyIdentifier(string methodName, string parameterName)
	{
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create("Host=unused.invalid;Username=unused");
		await using (dataSource.ConfigureAwait(true))
		{
			ServiceCollection services = [];
			services.AddSingleton(dataSource);
			services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
			services.AddOpsRotaPlusPostgreSQL();
			using ServiceProvider provider = services.BuildServiceProvider();
			IOpsRotaPlusDataOperations dataOperations = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
			MethodInfo method = typeof(IOpsRotaPlusDataOperations).GetMethod(methodName)!;
			object[] arguments = [.. method.GetParameters().Select(parameter => Argument(parameter, parameter.Name == parameterName))];

			ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
				() => (Task)method.Invoke(dataOperations, BindingFlags.DoNotWrapExceptions, binder: null, arguments, culture: null)!).ConfigureAwait(true);

			Assert.Equal(parameterName, exception.ParamName);
		}
	}

	/// <summary>Builds a valid argument for a parameter, or the empty identifier for the one under test.</summary>
	private static object Argument(ParameterInfo parameter, bool isEmpty)
	{
		if (parameter.ParameterType == typeof(Guid))
		{
			return isEmpty ? Guid.Empty : Guid.NewGuid();
		}

		if (parameter.ParameterType == typeof(DateTime))
		{
			return DateTime.UtcNow;
		}

		return parameter.ParameterType == typeof(CancellationToken) ? TestContext.Current.CancellationToken : 1;
	}
}
