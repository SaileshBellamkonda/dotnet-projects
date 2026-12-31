// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Security.Cryptography;

using Google.Protobuf;

namespace GoldBull.NetTiller.Protocol.Gnmi;

/// <summary>
/// Tests of the protocol definitions the package vendors and of the code generated from them: the files are the pinned upstream files, the messages round-trip and nothing generated is public.
/// </summary>
public sealed class GeneratedCodeTests
{
	private static readonly Assembly _package = typeof(GnmiBuilderExtensions).Assembly;

	/// <summary>The SHA-256 of each vendored file at the pinned revision, by its path below <c>proto_root/github.com/openconfig</c>.</summary>
	private static readonly SortedDictionary<string, string> _pinned = new(StringComparer.Ordinal)
	{
		["bootz/proto/bootz.proto"] = "3429ae2d14ebc1b28e6cb2808be60f68c5f67dea0cb0e1966dee17ff7c373e46",
		["gnmi/proto/gnmi/gnmi.proto"] = "45abf90bfee289544e2430c8ce1b5b10e4f851736a508ddba54d3cf12e82f7b7",
		["gnmi/proto/gnmi_ext/gnmi_ext.proto"] = "b0e96bd0c540cf249512783ee5abeb3f0d05805115f18c7d714ac90316981e2e",
		["gnoi/bootconfig/bootconfig.proto"] = "b44a140adbd9870c919441f5e5972ce18dde8bea6e249971faf6f27d963debfe",
		["gnoi/common/common.proto"] = "45d64bbd89fd952cee3a83ee5657a14d534f09089f1ccd3c5088bd268c457f13",
		["gnoi/factory_reset/factory_reset.proto"] = "72e950fa8d978a01d4289bcf631900077dc12e75cf45ec49751e25933a797a9f",
		["gnoi/file/file.proto"] = "9a2c133f0b745e5400ccb4c4ce0384e97854c38cb5445cd22dcde6414c01d971",
		["gnoi/os/os.proto"] = "ad71f1e2e9a7cf6b4b0a88eabc872f45e2fd5867e6850fb441c43de9fe943a4c",
		["gnoi/system/system.proto"] = "fa5d4ff283af2178207dd94755ca5c901fd08a13ac44d28d8ae06a53cb8df30e",
		["gnoi/types/types.proto"] = "f2cfcaf19623b93e1ce5c075bd745ea0b81e6b982f0752e9fb8297da2b85c12b",
		["gnsi/authz/authz.proto"] = "0b528a5befd033ca1be49a3936dae1eea3a7ddab6d74208626cd313d1ecddaab",
		["gnsi/certz/certz.proto"] = "76b83c8d5dce49be97a21f49c6bf700216059d61c658c1c0846fbfb5679e58ed",
		["gnsi/credentialz/credentialz.proto"] = "1716e50227b0569c6b442db5aeae9e74b017820dc9cde78df2891d31e7990fda",
		["gnsi/pathz/pathz.proto"] = "27d9bffb4c82ba8eb3abd3f1b79873a2c0cece0298d9bfc1fe055946d376988e",
	};

	private static string VendorRoot()
	{
		for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
		{
			if (File.Exists(Path.Combine(folder.FullName, "dotnet-projects.slnx")))
			{
				return Path.Combine(folder.FullName, "src", "nettiller", "Protocol", "Gnmi", "proto_root");
			}
		}

		throw new DirectoryNotFoundException("No folder above the test binaries holds the solution file.");
	}

	private static bool IsFromThePackages(Type type) =>
		type.Namespace is { } name && (name.StartsWith("Google.", StringComparison.Ordinal) || name.StartsWith("Grpc.", StringComparison.Ordinal));

	private static IEnumerable<Type> Unwrap(Type type) =>
		type.HasElementType ? Unwrap(type.GetElementType()!) : type.GetGenericArguments().SelectMany(Unwrap).Prepend(type);

	private static IEnumerable<Type> SignatureTypes(MemberInfo member) => member switch
	{
		MethodBase method => method.GetParameters().Select(static parameter => parameter.ParameterType).Concat(method is MethodInfo returning ? [returning.ReturnType] : []),
		PropertyInfo property => [property.PropertyType],
		FieldInfo field => [field.FieldType],
		EventInfo raised => [raised.EventHandlerType!],
		_ => [],
	};

	/// <summary>
	/// The vendored folder holds exactly the pinned files, byte for byte as upstream has them, so an edit, a new file or a checkout that rewrites the line endings fails.
	/// </summary>
	[Fact]
	public void VendoredFiles_ShouldBeThePinnedUpstreamFiles()
	{
		string root = Path.Combine(VendorRoot(), "github.com", "openconfig");

		SortedDictionary<string, string> found = new(StringComparer.Ordinal);
		foreach (string file in Directory.EnumerateFiles(VendorRoot(), "*.proto", SearchOption.AllDirectories))
		{
			found[Path.GetRelativePath(root, file).Replace('\\', '/')] = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
		}

		Assert.Equal(_pinned, found);
	}

	/// <summary>
	/// A capability request keeps its extension through the wire format.
	/// </summary>
	[Fact]
	public void CapabilityRequest_ShouldRoundTrip()
	{
		global::Gnmi.CapabilityRequest request = new()
		{
			Extension = { new global::GnmiExt.Extension { RegisteredExt = new global::GnmiExt.RegisteredExtension { Id = global::GnmiExt.ExtensionID.EidExperimental, Msg = ByteString.CopyFromUtf8("lab") } } },
		};

		global::Gnmi.CapabilityRequest read = global::Gnmi.CapabilityRequest.Parser.ParseFrom(request.ToByteArray());

		Assert.Equal(request, read);
	}

	/// <summary>
	/// A set request keeps its prefix, deletes and updates through the wire format.
	/// </summary>
	[Fact]
	public void SetRequest_ShouldRoundTrip()
	{
		global::Gnmi.Path hostname = new() { Elem = { new global::Gnmi.PathElem { Name = "system" }, new global::Gnmi.PathElem { Name = "hostname" } } };
		global::Gnmi.SetRequest request = new()
		{
			Prefix = new global::Gnmi.Path { Origin = "openconfig", Target = "lab-router" },
			Delete = { hostname },
			Update = { new global::Gnmi.Update { Path = hostname, Val = new global::Gnmi.TypedValue { JsonIetfVal = ByteString.CopyFromUtf8("\"r1\"") } } },
		};

		global::Gnmi.SetRequest read = global::Gnmi.SetRequest.Parser.ParseFrom(request.ToByteArray());

		Assert.Equal(request, read);
	}

	/// <summary>
	/// The services the package calls, and that its tests serve, have a client and a server base; the other definitions give messages only.
	/// </summary>
	[Fact]
	public void Services_ShouldBeGeneratedForTheCalledDefinitionsOnly()
	{
		string[] generated = [.. _package.GetTypes()
			.Where(static type => type.IsNested && (type.BaseType?.Namespace == "Grpc.Core" || type.GetCustomAttributesData().Any(static data => data.AttributeType.Name == "BindServiceMethodAttribute")))
			.Select(static type => type.FullName!.Replace('+', '.'))
			.Order(StringComparer.Ordinal)];

		string[] expected =
		[
			"Gnmi.gNMI.gNMIBase",
			"Gnmi.gNMI.gNMIClient",
			"Gnoi.FactoryReset.FactoryReset.FactoryResetBase",
			"Gnoi.FactoryReset.FactoryReset.FactoryResetClient",
			"Gnoi.File.File.FileBase",
			"Gnoi.File.File.FileClient",
			"Gnoi.Os.OS.OSBase",
			"Gnoi.Os.OS.OSClient",
			"Gnoi.System.System.SystemBase",
			"Gnoi.System.System.SystemClient",
		];

		Assert.Equal(expected, generated);
	}

	/// <summary>
	/// Nothing generated from the definitions is public: the package exports types of its own namespace only.
	/// </summary>
	[Fact]
	public void ExportedTypes_ShouldAllBeInThePackageNamespace()
	{
		Assert.NotNull(_package.GetType("Gnmi.SetRequest", throwOnError: false));

		Assert.All(_package.GetExportedTypes(), static type => Assert.StartsWith("GoldBull.NetTiller.Protocol.Gnmi", type.Namespace, StringComparison.Ordinal));
	}

	/// <summary>
	/// No public member of the package takes or returns a type of the protobuf or gRPC packages.
	/// </summary>
	[Fact]
	public void PublicMembers_ShouldNotExposeProtobufOrGrpcTypes()
	{
		IEnumerable<string> exposed =
			from type in _package.GetExportedTypes()
			from member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
			from used in SignatureTypes(member).SelectMany(Unwrap)
			where IsFromThePackages(used)
			select $"{type.FullName}.{member.Name}: {used.FullName}";

		Assert.Empty(exposed);
	}
}
