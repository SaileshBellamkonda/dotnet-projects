// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Tests of the checks that <see cref="InternalMethodTaskActivity"/> makes of the upstream <see cref="MethodTaskActivity"/> it depends on.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InternalMethodTaskActivityCompatibilityTests
{
	/// <summary>
	/// Verifies that the installed upstream version passes the check, however often it is called.
	/// </summary>
	[Fact]
	public void EnsureCompatible_WithTheInstalledUpstream_Passes()
	{
		// Act
		Exception? first = Record.Exception(InternalMethodTaskActivity.EnsureCompatible);
		Exception? second = Record.Exception(InternalMethodTaskActivity.EnsureCompatible);

		// Assert
		Assert.Null(first);
		Assert.Null(second);
	}

	/// <summary>
	/// Verifies that the constructor installs a <see cref="VerbatimDateJsonDataConverter"/> in the base field.
	/// </summary>
	[Fact]
	public void Constructor_AnyActivity_InstallsTheVerbatimConverterInTheBaseField()
	{
		// Arrange
		FieldInfo field = InternalMethodTaskActivity.FindConverterField(typeof(MethodTaskActivity), InternalMethodTaskActivity.BASE_CONVERTER_FIELD_NAME);

		// Act
		InternalMethodTaskActivity activity = new(null, InternalMethodTaskActivity.ProbeMethod);

		// Assert
		Assert.IsType<VerbatimDateJsonDataConverter>(field.GetValue(activity));
	}

	/// <summary>
	/// Verifies that the self-check accepts an activity that binds the probe strings verbatim.
	/// </summary>
	[Fact]
	public void VerifyVerbatimBinding_WithTheConverterInstalled_Passes()
	{
		// Arrange
		InternalMethodTaskActivity probe = new(null, InternalMethodTaskActivity.ProbeMethod);

		// Act
		Exception? failure = Record.Exception(() => InternalMethodTaskActivity.VerifyVerbatimBinding(probe));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the self-check is behavioural: when the base binder goes back to date parsing, it fails with a clear message and not at the first production run.
	/// </summary>
	[Fact]
	public void VerifyVerbatimBinding_WhenTheBinderParsesDates_ThrowsAClearError()
	{
		// Arrange
		InternalMethodTaskActivity probe = new(null, InternalMethodTaskActivity.ProbeMethod);
		InternalMethodTaskActivity.FindConverterField(typeof(MethodTaskActivity), InternalMethodTaskActivity.BASE_CONVERTER_FIELD_NAME)
			.SetValue(probe, new TypelessJsonDataConverter());

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => InternalMethodTaskActivity.VerifyVerbatimBinding(probe));

		// Assert
		Assert.Contains("keeps date-shaped strings verbatim", exception.Message, StringComparison.Ordinal);
		Assert.Contains("LLL.DurableTask.Worker", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the installed upstream binds a parameter typed with a type argument against the closed method, which is what the generic self-check looks at.
	/// </summary>
	[Fact]
	public void VerifyGenericBinding_WithTheInstalledUpstream_Passes()
	{
		// Arrange
		InternalMethodTaskActivity probe = new(null, InternalMethodTaskActivity.ProbeGenericMethod);

		// Act
		Exception? failure = Record.Exception(() => InternalMethodTaskActivity.VerifyGenericBinding(probe));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the generic self-check is behavioural: when the upstream binder reads the open method again, it fails with a clear message and not at the first production run.
	/// </summary>
	[Fact]
	public void VerifyGenericBinding_WhenTheUpstreamBindsTheOpenMethod_ThrowsAClearError()
	{
		// Arrange
		InternalMethodTaskActivity probe = new(null, InternalMethodTaskActivity.ProbeGenericMethod, OpenMethodTwin);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => InternalMethodTaskActivity.VerifyGenericBinding(probe));

		// Assert
		Assert.Contains("generic type argument", exception.Message, StringComparison.Ordinal);
		Assert.Contains("LLL.DurableTask.Worker", exception.Message, StringComparison.Ordinal);
		Assert.NotNull(exception.InnerException);
	}

	/// <summary>
	/// Verifies that a twin that binds without error but over another type than the probe's type argument is also reported.
	/// </summary>
	[Fact]
	public void VerifyGenericBinding_WhenTheBoundMethodIsClosedOverAnotherType_ThrowsAClearError()
	{
		// Arrange
		InternalMethodTaskActivity probe = new(null, InternalMethodTaskActivity.ProbeGenericMethod, static (instance, closed) => new InternalMethodTaskActivity(instance, ReplaceTypeArgument(closed)));

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => InternalMethodTaskActivity.VerifyGenericBinding(probe));

		// Assert
		Assert.Contains("generic type argument", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the converter field is found on the installed upstream type, and is an instance field.
	/// </summary>
	[Fact]
	public void FindConverterField_OnTheUpstreamType_ReturnsAnInstanceField()
	{
		// Act
		FieldInfo field = InternalMethodTaskActivity.FindConverterField(typeof(MethodTaskActivity), InternalMethodTaskActivity.BASE_CONVERTER_FIELD_NAME);

		// Assert
		Assert.False(field.IsStatic);
		Assert.True(field.FieldType.IsAssignableFrom(typeof(VerbatimDateJsonDataConverter)));
	}

	/// <summary>
	/// Verifies that a missing field is reported with the name of what is missing and where.
	/// </summary>
	[Fact]
	public void FindConverterField_WhenTheFieldIsMissing_ThrowsAClearError()
	{
		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => InternalMethodTaskActivity.FindConverterField(typeof(UpstreamWithoutMembers), InternalMethodTaskActivity.BASE_CONVERTER_FIELD_NAME));

		// Assert
		Assert.Contains(InternalMethodTaskActivity.BASE_CONVERTER_FIELD_NAME, exception.Message, StringComparison.Ordinal);
		Assert.Contains(typeof(UpstreamWithoutMembers).FullName!, exception.Message, StringComparison.Ordinal);
		Assert.Contains("LLL.DurableTask.Worker", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a field that became static, or whose type can no longer hold the converter, is rejected.
	/// </summary>
	/// <param name="upstream">The upstream stand-in.</param>
	[Theory]
	[InlineData(typeof(UpstreamWithStaticConverter))]
	[InlineData(typeof(UpstreamWithUnrelatedConverterType))]
	public void FindConverterField_WhenTheFieldChangedShape_ThrowsAClearError(Type upstream)
	{
		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => InternalMethodTaskActivity.FindConverterField(upstream, InternalMethodTaskActivity.BASE_CONVERTER_FIELD_NAME));

		// Assert
		Assert.Contains(InternalMethodTaskActivity.BASE_CONVERTER_FIELD_NAME, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the binder method is found on the installed upstream type.
	/// </summary>
	[Fact]
	public void FindPrepareParametersMethod_OnTheUpstreamType_ReturnsTheMethod()
	{
		// Act
		MethodInfo method = InternalMethodTaskActivity.FindPrepareParametersMethod(typeof(MethodTaskActivity), InternalMethodTaskActivity.PREPARE_PARAMETERS_METHOD_NAME);

		// Assert
		Assert.False(method.IsStatic);
		Assert.Equal(InternalMethodTaskActivity.PREPARE_PARAMETERS_METHOD_NAME, method.Name);
	}

	/// <summary>
	/// Verifies that a missing binder method, or one with another signature, is reported with the signature that is needed.
	/// </summary>
	/// <param name="upstream">The upstream stand-in.</param>
	[Theory]
	[InlineData(typeof(UpstreamWithoutMembers))]
	[InlineData(typeof(UpstreamWithOtherBinderSignature))]
	[InlineData(typeof(UpstreamWithStaticBinder))]
	public void FindPrepareParametersMethod_WhenTheMethodChangedShape_ThrowsAClearError(Type upstream)
	{
		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => InternalMethodTaskActivity.FindPrepareParametersMethod(upstream, InternalMethodTaskActivity.PREPARE_PARAMETERS_METHOD_NAME));

		// Assert
		Assert.Contains(InternalMethodTaskActivity.PREPARE_PARAMETERS_METHOD_NAME, exception.Message, StringComparison.Ordinal);
		Assert.Contains("Dictionary<Type, Func<object>>", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Creates a twin that stands in for an upstream that binds the open generic definition: the closed method is replaced by its definition in the upstream field.
	/// </summary>
	/// <param name="instance">The activity instance.</param>
	/// <param name="closed">The closed method.</param>
	/// <returns>The twin.</returns>
	private static InternalMethodTaskActivity OpenMethodTwin(object? instance, MethodInfo closed)
	{
		InternalMethodTaskActivity twin = new(instance, closed);
		FieldInfo methodField = typeof(MethodTaskActivity)
			.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
			.Single(static field => field.FieldType == typeof(MethodInfo));
		methodField.SetValue(twin, closed.GetGenericMethodDefinition());
		return twin;
	}

	/// <summary>
	/// Returns the generic probe closed over another type that still accepts the probe value, so binding succeeds but the type argument no longer matches.
	/// </summary>
	/// <param name="closed">The closed probe method.</param>
	/// <returns>The probe closed over <see cref="object"/>.</returns>
	private static MethodInfo ReplaceTypeArgument(MethodInfo closed)
		=> closed.GetGenericMethodDefinition().MakeGenericMethod(typeof(object));

	/// <summary>
	/// An upstream stand-in that has none of the members.
	/// </summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Inspected by reflection only.")]
	private sealed class UpstreamWithoutMembers;

	/// <summary>
	/// An upstream stand-in whose converter field is static.
	/// </summary>
	[SuppressMessage("Performance", "CA1823:Avoid unused private fields", Justification = "Found by reflection.")]
	[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed", Justification = "Found by reflection.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Inspected by reflection only.")]
	private sealed class UpstreamWithStaticConverter
	{
		private static readonly DataConverter _dataConverter = new TypelessJsonDataConverter();
	}

	/// <summary>
	/// An upstream stand-in whose converter field has a type the verbatim converter cannot be stored in.
	/// </summary>
	[SuppressMessage("Performance", "CA1823:Avoid unused private fields", Justification = "Found by reflection.")]
	[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed", Justification = "Found by reflection.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Inspected by reflection only.")]
	private sealed class UpstreamWithUnrelatedConverterType
	{
		private readonly string _dataConverter = string.Empty;
	}

	/// <summary>
	/// An upstream stand-in whose binder takes other parameters.
	/// </summary>
	[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Found by reflection and must be an instance method.")]
	[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed", Justification = "Found by reflection.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Inspected by reflection only.")]
	private sealed class UpstreamWithOtherBinderSignature
	{
		private object[] PrepareParameters(string input) => [input];
	}

	/// <summary>
	/// An upstream stand-in whose binder became static.
	/// </summary>
	[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed", Justification = "Found by reflection.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Inspected by reflection only.")]
	private sealed class UpstreamWithStaticBinder
	{
		private static object[] PrepareParameters(string input, Dictionary<Type, Func<object>> factories) => [input, factories];
	}
}
