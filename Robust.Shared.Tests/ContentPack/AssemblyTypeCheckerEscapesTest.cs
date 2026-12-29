using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Moq;
using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;

namespace Robust.Shared.Tests.ContentPack;

/// <summary>
/// Tests assemblies that the C# compiler would never emit, so they're built by hand.
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.All)]
[TestOf(typeof(AssemblyTypeChecker))]
internal sealed class AssemblyTypeCheckerEscapesTest
{
    private const string AccessorNamespace = "System.Runtime.CompilerServices";
    private const string AccessorName = "UnsafeAccessorAttribute";

    [Test]
    public void ValidAssemblyAllowed()
    {
        var asm = new TestAssembly();
        var outer = asm.AddType("Content.Test", "Outer");
        asm.AddType("", "Global");
        asm.AddField(outer, "Number", b => b.Int32());
        asm.Nest(asm.AddType("", "Nested"), outer);
        asm.Nest(asm.AddType("", "<Content.Test.IFoo.Bar>d__1"), outer);

        AssertAllowed(asm);
    }

    [TestCase(ILOpCode.Conv_ovf_u1)]
    [TestCase(ILOpCode.Conv_ovf_u2)]
    [TestCase(ILOpCode.Conv_ovf_u1_un)]
    [TestCase(ILOpCode.Conv_ovf_u2_un)]
    public void CheckedUnsignedNarrowingAllowed(ILOpCode opCode)
    {
        var asm = new TestAssembly();
        asm.AddType("Content.Test", "NumericConversions");
        var signature = new BlobBuilder();
        new BlobEncoder(signature).MethodSignature().Parameters(1,
            r => r.Type().Int32(), p => p.AddParameter().Type().Int32());
        asm.AddMethod("Narrow", signature, code =>
        {
            code.OpCode(ILOpCode.Ldarg_0);
            code.OpCode(opCode);
            code.OpCode(ILOpCode.Ret);
        });

        AssertAllowed(asm);
    }

    [Test]
    public void DottedTypeNameBlocked()
    {
        var asm = new TestAssembly();
        asm.AddType("", $"{AccessorNamespace}.{AccessorName}");

        AssertBlocked(asm, "Type names may not contain dots");
    }

    [Test]
    public void DottedNestedTypeNameBlocked()
    {
        var asm = new TestAssembly();
        var outer = asm.AddType("Content.Test", "Outer");
        asm.Nest(asm.AddType("", $"{AccessorNamespace}.{AccessorName}"), outer);

        AssertBlocked(asm, "Type names may not contain dots");
    }

    [Test]
    public void NestedTypeNamespaceBlocked()
    {
        var asm = new TestAssembly();
        var outer = asm.AddType("Content.Test", "Outer");
        asm.Nest(asm.AddType(AccessorNamespace, AccessorName), outer);

        AssertBlocked(asm, "Nested types may not have a namespace");
    }

    [Test]
    public void DottedTypeReferenceBlocked()
    {
        var asm = new TestAssembly();
        var parent = asm.AddTypeRef(asm.RobustShared, "Robust.Shared.GameObjects", "EntityUid");
        asm.AddTypeRef(parent, "", $"{AccessorNamespace}.{AccessorName}");

        AssertBlocked(asm, "Access to type not allowed");
    }

    [Test]
    public void RefFieldBlocked()
    {
        var asm = new TestAssembly();
        asm.AddField(asm.AddType("Content.Test", "Holder"), "Ref", b => b.Builder.WriteBytes(new byte[] { 0x10, 0x08 })); // int32&

        AssertBlocked(asm, "Ref fields are not allowed");
    }

    [Test]
    public void TypedReferenceFieldBlocked()
    {
        var asm = new TestAssembly();
        asm.AddField(asm.AddType("Content.Test", "Holder"), "Ref", b => b.Builder.WriteByte(0x16));

        AssertBlocked(asm, "Ref fields are not allowed");
    }

    [Test]
    public void FunctionPointerFieldRejectedWithoutThrowing()
    {
        var asm = new TestAssembly();
        asm.AddField(asm.AddType("Content.Test", "Holder"), "Pointer",
            b => b.Builder.WriteBytes(new byte[] { 0x1b, 0x00, 0x00, 0x01 }));

        AssertBlocked(asm, "Function pointer signatures are not allowed");
    }

    [Test]
    public void FunctionPointerMethodRejectedWithoutThrowing()
    {
        var asm = new TestAssembly();
        asm.AddType("Content.Test", "Holder");
        var signature = new BlobBuilder();
        signature.WriteBytes(new byte[] { 0x00, 0x00, 0x1b, 0x00, 0x00, 0x01 });
        asm.AddMethod("Pointer", signature, code =>
        {
            code.LoadConstantI4(0);
            code.OpCode(ILOpCode.Ret);
        });

        AssertBlocked(asm, "Function pointer signatures are not allowed");
    }

    [Test]
    public void TypedReferenceLocalRejected()
    {
        var asm = new TestAssembly();
        asm.AddType("Content.Test", "Holder");
        var signature = new BlobBuilder();
        new BlobEncoder(signature).MethodSignature().Parameters(0, r => r.Void(), _ => { });
        var locals = new BlobBuilder();
        locals.WriteBytes(new byte[] { 0x07, 0x01, 0x16 });

        asm.AddMethod("Local", signature, code => code.OpCode(ILOpCode.Ret),
            asm.Metadata.AddStandaloneSignature(asm.Metadata.GetOrAddBlob(locals)));

        AssertBlocked(asm, "TypedReference locals are not allowed");
    }

    [TestCase(ILOpCode.Mkrefany)]
    [TestCase(ILOpCode.Refanyval)]
    [TestCase(ILOpCode.Refanytype)]
    public void TypedReferenceInstructionRejected(ILOpCode opCode)
    {
        var asm = new TestAssembly();
        asm.AddType("Content.Test", "Holder");
        var signature = new BlobBuilder();
        new BlobEncoder(signature).MethodSignature().Parameters(0, r => r.Void(), _ => { });
        asm.AddMethod("TypedRef", signature, code =>
        {
            code.OpCode(opCode);
            if (opCode != ILOpCode.Refanytype)
                code.Token(asm.AddTypeRef(asm.Runtime, "System", "Int32"));
            code.OpCode(ILOpCode.Ret);
        });

        AssertBlocked(asm, $"Instruction not allowed: {opCode}");
    }

    [Test]
    public void GenericBaseTypeChecked()
    {
        var asm = new TestAssembly();
        var weakReference = asm.AddTypeRef(asm.Runtime, "System", "WeakReference`1");
        var signature = new BlobBuilder();
        new BlobEncoder(signature).TypeSpecificationSignature()
            .GenericInstantiation(weakReference, 1, false)
            .AddArgument()
            .String();

        asm.AddType("Content.Test", "Bad", asm.Metadata.AddTypeSpecification(asm.Metadata.GetOrAddBlob(signature)));

        AssertBlocked(asm, "Inheriting of type not allowed");
    }

    [Test]
    public void InterfaceOnContentBaseChecked()
    {
        var asm = new TestAssembly();
        var parent = asm.AddType("Content.Test", "Parent");
        var child = asm.AddType("Content.Test", "Child", parent);
        asm.Metadata.AddInterfaceImplementation(child, asm.AddTypeRef(asm.Runtime, "System", "Uri"));

        AssertBlocked(asm, "Implementing of interface not allowed");
    }

    [Test]
    [TestCase(ILOpCode.Ldsfld, true)]
    [TestCase(ILOpCode.Ldsflda, true)] // The C# compiler emits this for method calls.
    [TestCase(ILOpCode.Stsfld, false)]
    public void ExternalReadonlyStructField(ILOpCode opCode, bool allowed)
    {
        var asm = new TestAssembly();
        var entityUid = asm.AddTypeRef(asm.RobustShared, "Robust.Shared.GameObjects", nameof(EntityUid));
        var signature = new BlobBuilder();
        new BlobEncoder(signature).FieldSignature().Type(entityUid, true);
        asm.AddFieldAccess(entityUid, nameof(EntityUid.Invalid), signature, opCode);

        if (allowed)
            AssertAllowed(asm);
        else
            AssertBlocked(asm, "Writing to external readonly fields is not allowed");
    }

    [Test]
    public void ExternalReadonlyReferenceFieldAddressAllowed()
    {
        var asm = new TestAssembly();
        var type = asm.AddTypeRef(asm.Runtime, "System", "String");
        var signature = new BlobBuilder();
        new BlobEncoder(signature).FieldSignature().String();
        asm.AddFieldAccess(type, "Empty", signature, ILOpCode.Ldsflda);

        AssertAllowed(asm);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ExternalReadonlyReferenceFieldPassedByReference(bool readOnly)
    {
        var asm = new TestAssembly();
        asm.AddType("Content.Test", "Caller");
        var type = asm.AddTypeRef(asm.Runtime, "System", "String");
        var signature = new BlobBuilder();
        new BlobEncoder(signature).FieldSignature().String();
        var field = asm.Metadata.AddMemberReference(type, asm.Metadata.GetOrAddString("Empty"),
            asm.Metadata.GetOrAddBlob(signature));

        var inAttr = asm.AddTypeRef(asm.Runtime, "System.Runtime.InteropServices", "InAttribute");
        var targetSig = new BlobBuilder();
        new BlobEncoder(targetSig).MethodSignature().Parameters(1, r => r.Void(), p =>
        {
            var parameter = p.AddParameter();
            if (readOnly)
                parameter.CustomModifiers().AddModifier(inAttr, false);
            parameter.Type(isByRef: true).String();
        });
        var target = asm.AddMethod("Read", targetSig, code =>
        {
            code.LoadArgument(0);
            code.OpCode(ILOpCode.Ldind_ref);
            code.OpCode(ILOpCode.Pop);
            code.OpCode(ILOpCode.Ret);
        });

        var callerSig = new BlobBuilder();
        new BlobEncoder(callerSig).MethodSignature().Parameters(0, r => r.Void(), _ => { });
        asm.AddMethod("Caller", callerSig, code =>
        {
            code.OpCode(ILOpCode.Ldsflda);
            code.Token(field);
            code.Call(target);
            code.OpCode(ILOpCode.Ret);
        });

        if (readOnly)
            AssertAllowed(asm);
        else
            AssertBlocked(asm, "Passing a readonly reference as writable");
    }

    [Test]
    public void ExternalReadonlyFieldMatchedBySignature()
    {
        // The resolver supplies a metadata-only dependency with two equally named fields.
        // The mutable int field must not hide the readonly string field.
        var external = new TestAssembly("Robust.Shared");
        var type = external.AddType("Robust.Shared.GameObjects", nameof(EntityUid));
        external.AddField(type, "Invalid", b => b.Int32(), FieldAttributes.Public | FieldAttributes.Static);
        external.AddField(type, "Invalid", b => b.String(),
            FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.InitOnly);
        using var module = (MemoryStream) external.Build();

        var asm = new TestAssembly();
        var entityUid = asm.AddTypeRef(asm.RobustShared, "Robust.Shared.GameObjects", nameof(EntityUid));
        var sig = new BlobBuilder();
        new BlobEncoder(sig).FieldSignature().String();
        asm.AddFieldAccess(entityUid, "Invalid", sig, ILOpCode.Stsfld);

        var (result, errors) = Check(asm, new Dictionary<string, byte[]> { ["Robust.Shared"] = module.ToArray() });
        Assert.That(result, Is.False);
        Assert.That(errors, Has.Some.Contains("Writing to external readonly fields is not allowed"));
    }

    [Test]
    public void VirtualObjectMethodOnProvenReadonlyReceiverAllowed()
    {
        var asm = new TestAssembly();
        asm.AddType("Content.Test", "Caller");
        var entityUid = asm.AddTypeRef(asm.RobustShared, "Robust.Shared.GameObjects", nameof(EntityUid));
        var fieldSig = new BlobBuilder();
        new BlobEncoder(fieldSig).FieldSignature().Type(entityUid, true);
        var field = asm.Metadata.AddMemberReference(entityUid, asm.Metadata.GetOrAddString(nameof(EntityUid.Invalid)),
            asm.Metadata.GetOrAddBlob(fieldSig));
        var objectType = asm.AddTypeRef(asm.Runtime, "System", "Object");
        var toStringSig = new BlobBuilder();
        new BlobEncoder(toStringSig).MethodSignature(isInstanceMethod: true).Parameters(0,
            r => r.Type().String(), _ => { });
        var toString = asm.Metadata.AddMemberReference(objectType, asm.Metadata.GetOrAddString("ToString"),
            asm.Metadata.GetOrAddBlob(toStringSig));
        var sig = new BlobBuilder();
        new BlobEncoder(sig).MethodSignature().Parameters(0, r => r.Void(), _ => { });
        asm.AddMethod("CallVirtual", sig, code =>
        {
            code.OpCode(ILOpCode.Ldsflda);
            code.Token(field);
            code.OpCode(ILOpCode.Constrained);
            code.Token(entityUid);
            code.OpCode(ILOpCode.Callvirt);
            code.Token(toString);
            code.OpCode(ILOpCode.Pop);
            code.OpCode(ILOpCode.Ret);
        });

        AssertAllowed(asm);
    }

    [TestCase(false, false, false)]
    [TestCase(true, true, false)]
    [TestCase(true, false, true)]
    [TestCase(true, false, false)]
    public void OwnConstrainedReceiverOverrideChecked(bool annotated, bool newSlot, bool writes)
    {
        var asm = new TestAssembly();
        asm.AddOwnConstrainedReceiverCall(annotated, newSlot, writes);
        if (!annotated || newSlot)
            AssertBlocked(asm, "on a readonly reference is not allowed");
        else if (writes)
            AssertBlocked(asm, "Writing to a readonly reference is not allowed");
        else
            AssertAllowed(asm);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void InitAccessorRequiresWritableReceiver(bool callerReadonly)
    {
        var asm = new TestAssembly();
        asm.AddInitReceiverCall(callerReadonly);
        if (callerReadonly)
            AssertBlocked(asm, "on a readonly reference is not allowed");
        else
            AssertAllowed(asm);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void CoreLibValueTypeReadonlyGetterAllowed(bool nullable)
    {
        var asm = new TestAssembly();
        asm.AddType("Content.Test", "Caller");

        EntityHandle type;
        if (nullable)
        {
            var nullableType = asm.AddTypeRef(asm.Runtime, "System", "Nullable`1");
            var spec = new BlobBuilder();
            new BlobEncoder(spec).TypeSpecificationSignature().GenericInstantiation(nullableType, 1, true)
                .AddArgument().Int32();
            type = asm.Metadata.AddTypeSpecification(asm.Metadata.GetOrAddBlob(spec));
        }
        else
            type = asm.AddTypeRef(asm.Runtime, "System", "DateTime");

        var getterSig = new BlobBuilder();
        new BlobEncoder(getterSig).MethodSignature(isInstanceMethod: true).Parameters(0, r =>
        {
            if (nullable)
                r.Type().Boolean();
            else
                r.Type().Int64();
        }, _ => { });
        var getter = asm.Metadata.AddMemberReference(type,
            asm.Metadata.GetOrAddString(nullable ? "get_HasValue" : "get_Ticks"),
            asm.Metadata.GetOrAddBlob(getterSig));

        var inAttr = asm.AddTypeRef(asm.Runtime, "System.Runtime.InteropServices", "InAttribute");
        var callerSig = new BlobBuilder();
        new BlobEncoder(callerSig).MethodSignature().Parameters(1, r => r.Void(), p =>
        {
            var param = p.AddParameter();
            param.CustomModifiers().AddModifier(inAttr, false);
            var paramType = param.Type(isByRef: true);
            if (nullable)
                paramType.GenericInstantiation(asm.AddTypeRef(asm.Runtime, "System", "Nullable`1"), 1, true)
                    .AddArgument().Int32();
            else
                paramType.Type(type, true);
        });
        asm.AddMethod("Caller", callerSig, code =>
        {
            code.LoadArgument(0);
            code.Call(getter);
            code.OpCode(ILOpCode.Pop);
            code.OpCode(ILOpCode.Ret);
        });

        AssertAllowed(asm);
    }

    [TestCase(false, false)]
    [TestCase(true, true)]
    [TestCase(true, false)]
    public void OwnReadonlyReceiverChecked(bool annotated, bool writes)
    {
        var asm = new TestAssembly();
        asm.AddOwnReadonlyReceiverCall(annotated, writes);
        if (!annotated)
            AssertBlocked(asm, "on a readonly reference is not allowed");
        else if (writes)
            AssertBlocked(asm, "Writing to a readonly reference is not allowed");
        else
            AssertAllowed(asm);
    }

    [Test]
    public void ExternalRefFieldBlocked()
    {
        var asm = new TestAssembly();
        var signature = new BlobBuilder();
        signature.WriteBytes(new byte[] { 0x06, 0x10, 0x08 }); // int32&
        var entityUid = asm.AddTypeRef(asm.RobustShared, "Robust.Shared.GameObjects", nameof(EntityUid));
        asm.AddFieldAccess(entityUid, "Ref", signature, ILOpCode.Ldsfld);

        AssertBlocked(asm, "Access to ref field not allowed");
    }

    [Test]
    public void ReadOnlyRefReadAllowed()
    {
        var asm = new TestAssembly();
        asm.AddSpanAccess(code => code.OpCode(ILOpCode.Ldind_u2));

        AssertAllowed(asm);
    }

    [Test]
    public void ReadOnlyRefWriteBlocked()
    {
        var asm = new TestAssembly();
        asm.AddSpanAccess(code =>
        {
            code.OpCode(ILOpCode.Dup);
            code.LoadConstantI4('a');
            code.OpCode(ILOpCode.Stind_i2);
        });

        AssertBlocked(asm, "Writing to a readonly reference is not allowed");
    }

    [Test]
    public void ReadOnlyRefWriteThroughLocalBlocked()
    {
        var asm = new TestAssembly();
        asm.AddSpanAccess(code =>
        {
            code.StoreLocal(1);
            code.LoadLocal(1);
            code.LoadConstantI4('a');
            code.OpCode(ILOpCode.Stind_i2);
            code.LoadLocal(1);
        });

        AssertBlocked(asm, "Writing to a readonly reference is not allowed");
    }

    [Test]
    public void MissingReadOnlyModifierBlocked()
    {
        var asm = new TestAssembly();
        asm.AddSpanAccess(code => code.OpCode(ILOpCode.Ldind_u2), modifier: false);

        AssertBlocked(asm, "Unable to find method returning a reference");
    }

    private static void AssertAllowed(TestAssembly asm)
    {
        var (result, errors) = Check(asm);
        Assert.That(errors, Is.Empty);
        Assert.That(result, Is.True);
    }

    private static void AssertBlocked(TestAssembly asm, string message)
    {
        var (result, errors) = Check(asm);
        Assert.That(result, Is.False);
        Assert.That(errors, Has.Some.Contains(message));
    }

    private static (bool result, List<string> errors) Check(TestAssembly asm, IReadOnlyDictionary<string, byte[]>? modules = null)
    {
        var errors = new List<string>();
        var sawmill = new Mock<ISawmill>();
        sawmill.Setup(s => s.Error(It.IsAny<string>())).Callback<string>(errors.Add);

        var checker = new AssemblyTypeChecker(sawmill.Object) { VerifyIL = false, DisableTypeCheck = false };
        using var stream = asm.Build();
        using var resolver = checker.CreateResolver(modules);
        return (checker.CheckAssembly(stream, resolver), errors);
    }

    private sealed class TestAssembly
    {
        public readonly MetadataBuilder Metadata = new();
        public readonly AssemblyReferenceHandle Runtime;
        public readonly AssemblyReferenceHandle RobustShared;

        private readonly BlobBuilder _il = new();
        private readonly TypeReferenceHandle _object;
        private readonly List<(string Ns, string Name, EntityHandle Base, List<(string, BlobBuilder, FieldAttributes)> Fields)> _types = new();
        private readonly List<(TypeDefinitionHandle Nested, TypeDefinitionHandle Enclosing)> _nested = new();

        public TestAssembly(string assemblyName = "Content.Test")
        {
            Metadata.AddModule(0,
                Metadata.GetOrAddString($"{assemblyName}.dll"),
                Metadata.GetOrAddGuid(Guid.NewGuid()),
                default,
                default);

            Metadata.AddAssembly(Metadata.GetOrAddString(assemblyName),
                new Version(1, 0, 0, 0),
                default,
                default,
                0,
                AssemblyHashAlgorithm.None);

            Runtime = AddAssemblyRef("System.Runtime");
            RobustShared = AddAssemblyRef("Robust.Shared");
            _object = AddTypeRef(Runtime, "System", "Object");
        }

        private AssemblyReferenceHandle AddAssemblyRef(string name)
        {
            return Metadata.AddAssemblyReference(Metadata.GetOrAddString(name),
                new Version(1, 0, 0, 0),
                default,
                default,
                default,
                default);
        }

        public TypeReferenceHandle AddTypeRef(EntityHandle scope, string ns, string name)
        {
            return Metadata.AddTypeReference(scope, GetString(ns), Metadata.GetOrAddString(name));
        }

        public TypeDefinitionHandle AddType(string ns, string name, EntityHandle? baseType = null)
        {
            _types.Add((ns, name, baseType ?? _object, []));
            // Row 1 is <Module>.
            return MetadataTokens.TypeDefinitionHandle(_types.Count + 1);
        }

        public void Nest(TypeDefinitionHandle nested, TypeDefinitionHandle enclosing)
        {
            _nested.Add((nested, enclosing));
        }

        public void AddField(TypeDefinitionHandle type, string name, Action<SignatureTypeEncoder> encode,
            FieldAttributes attributes = FieldAttributes.Public)
        {
            var signature = new BlobBuilder();
            encode(new BlobEncoder(signature).FieldSignature());
            _types[MetadataTokens.GetRowNumber(type) - 2].Fields.Add((name, signature, attributes));
        }

        public MethodDefinitionHandle AddMethod(string name, BlobBuilder signature, Action<InstructionEncoder> body,
            StandaloneSignatureHandle locals = default, bool instance = false, MethodAttributes additionalAttributes = 0)
        {
            var code = new InstructionEncoder(new BlobBuilder());
            body(code);
            // A previous tiny method body may leave the stream unaligned. A new encoder
            // requires four-byte alignment even when this method itself uses a tiny header.
            _il.Align(4);
            return Metadata.AddMethodDefinition((instance ? MethodAttributes.Public : MethodAttributes.Public | MethodAttributes.Static) | additionalAttributes,
                MethodImplAttributes.IL,
                Metadata.GetOrAddString(name),
                Metadata.GetOrAddBlob(signature),
                new MethodBodyStreamEncoder(_il).AddMethodBody(code, localVariablesSignature: locals),
                default);
        }

        private void AddReadOnlyAttribute(EntityHandle target)
        {
            var attribute = AddTypeRef(Runtime, "System.Runtime.CompilerServices", "IsReadOnlyAttribute");
            var constructorSig = new BlobBuilder();
            new BlobEncoder(constructorSig).MethodSignature(isInstanceMethod: true).Parameters(0, r => r.Void(), _ => { });
            var constructor = Metadata.AddMemberReference(attribute, Metadata.GetOrAddString(".ctor"),
                Metadata.GetOrAddBlob(constructorSig));
            Metadata.AddCustomAttribute(target, constructor, Metadata.GetOrAddBlob(new byte[] { 1, 0, 0, 0 }));
        }

        public void AddOwnConstrainedReceiverCall(bool annotated, bool newSlot, bool writes)
        {
            var valueType = AddTypeRef(Runtime, "System", "ValueType");
            var holder = AddType("Content.Test", "Holder", valueType);
            var targetSignature = new BlobBuilder();
            new BlobEncoder(targetSignature).MethodSignature(isInstanceMethod: true).Parameters(0,
                r => r.Type().String(), _ => { });
            var target = AddMethod("ToString", targetSignature, code =>
            {
                if (writes)
                {
                    code.LoadArgument(0);
                    code.OpCode(ILOpCode.Initobj);
                    code.Token(holder);
                }
                code.LoadString(Metadata.GetOrAddUserString("value"));
                code.OpCode(ILOpCode.Ret);
            }, instance: true, additionalAttributes: MethodAttributes.Virtual | MethodAttributes.Final
                                                     | (newSlot ? MethodAttributes.NewSlot : 0));
            if (annotated)
                AddReadOnlyAttribute(target);

            var root = Metadata.AddMemberReference(_object, Metadata.GetOrAddString("ToString"),
                Metadata.GetOrAddBlob(targetSignature));
            var inAttr = AddTypeRef(Runtime, "System.Runtime.InteropServices", "InAttribute");
            var callerSig = new BlobBuilder();
            new BlobEncoder(callerSig).MethodSignature().Parameters(1, r => r.Void(), p =>
            {
                var param = p.AddParameter();
                param.CustomModifiers().AddModifier(inAttr, false);
                param.Type(isByRef: true).Type(holder, true);
            });
            AddMethod("Caller", callerSig, code =>
            {
                code.LoadArgument(0);
                code.OpCode(ILOpCode.Constrained);
                code.Token(holder);
                code.OpCode(ILOpCode.Callvirt);
                code.Token(root);
                code.OpCode(ILOpCode.Pop);
                code.OpCode(ILOpCode.Ret);
            });
        }

        public void AddInitReceiverCall(bool callerReadonly)
        {
            var valueType = AddTypeRef(Runtime, "System", "ValueType");
            var holder = AddType("Content.Test", "Holder", valueType);
            AddReadOnlyAttribute(holder);
            var initAttr = AddTypeRef(Runtime, "System.Runtime.CompilerServices", "IsExternalInit");
            var targetSignature = new BlobBuilder();
            new BlobEncoder(targetSignature).MethodSignature(isInstanceMethod: true).Parameters(0, r =>
            {
                r.CustomModifiers().AddModifier(initAttr, false);
                r.Void();
            }, _ => { });
            var target = AddMethod("set_Value", targetSignature, code =>
            {
                code.LoadArgument(0);
                code.OpCode(ILOpCode.Initobj);
                code.Token(holder);
                code.OpCode(ILOpCode.Ret);
            }, instance: true);

            var inAttr = AddTypeRef(Runtime, "System.Runtime.InteropServices", "InAttribute");
            var callerSig = new BlobBuilder();
            new BlobEncoder(callerSig).MethodSignature().Parameters(1, r => r.Void(), p =>
            {
                var param = p.AddParameter();
                if (callerReadonly)
                    param.CustomModifiers().AddModifier(inAttr, false);
                param.Type(isByRef: true).Type(holder, true);
            });
            AddMethod("Caller", callerSig, code =>
            {
                code.LoadArgument(0);
                code.Call(target);
                code.OpCode(ILOpCode.Ret);
            });
        }

        public void AddOwnReadonlyReceiverCall(bool annotated, bool writes)
        {
            var valueType = AddTypeRef(Runtime, "System", "ValueType");
            var holder = AddType("Content.Test", "Holder", valueType);
            var targetSignature = new BlobBuilder();
            new BlobEncoder(targetSignature).MethodSignature(isInstanceMethod: true).Parameters(0,
                r => r.Void(), _ => { });
            var target = AddMethod("Target", targetSignature, code =>
            {
                if (writes)
                {
                    code.LoadArgument(0);
                    code.OpCode(ILOpCode.Initobj);
                    code.Token(holder);
                }
                code.OpCode(ILOpCode.Ret);
            }, instance: true);

            if (annotated)
                AddReadOnlyAttribute(target);

            var inAttr = AddTypeRef(Runtime, "System.Runtime.InteropServices", "InAttribute");
            var callerSig = new BlobBuilder();
            new BlobEncoder(callerSig).MethodSignature().Parameters(1, r => r.Void(), p =>
            {
                var param = p.AddParameter();
                param.CustomModifiers().AddModifier(inAttr, false);
                param.Type(isByRef: true).Type(holder, true);
            });

            AddMethod("Caller", callerSig, code =>
            {
                code.LoadArgument(0);
                code.Call(target);
                code.OpCode(ILOpCode.Ret);
            });
        }

        /// <summary>
        /// Add a method that accesses a static field on another type.
        /// </summary>
        public void AddFieldAccess(EntityHandle parent, string field, BlobBuilder signature, ILOpCode opCode)
        {
            // Must be the last type, so that it owns the method.
            AddType("Content.Test", "Accessor");

            var member = Metadata.AddMemberReference(parent,
                Metadata.GetOrAddString(field),
                Metadata.GetOrAddBlob(signature));

            var code = new InstructionEncoder(new BlobBuilder());
            var isStore = opCode == ILOpCode.Stsfld;
            code.OpCode(isStore ? ILOpCode.Ldsfld : opCode);
            code.Token(member);
            code.OpCode(isStore ? ILOpCode.Stsfld : ILOpCode.Pop);
            if (isStore)
                code.Token(member);
            code.OpCode(ILOpCode.Ret);

            var methodSignature = new BlobBuilder();
            new BlobEncoder(methodSignature).MethodSignature().Parameters(0, r => r.Void(), _ => { });

            Metadata.AddMethodDefinition(MethodAttributes.Public | MethodAttributes.Static,
                MethodImplAttributes.IL,
                Metadata.GetOrAddString("Access"),
                Metadata.GetOrAddBlob(methodSignature),
                new MethodBodyStreamEncoder(_il).AddMethodBody(code),
                default);
        }

        /// <summary>
        /// Add a method that gets a reference to a character in a string, and does something with it.
        /// </summary>
        public void AddSpanAccess(Action<InstructionEncoder> encode, bool modifier = true)
        {
            // Must be the last type, so that it owns the method.
            AddType("Content.Test", "Accessor");

            var span = AddTypeRef(Runtime, "System", "ReadOnlySpan`1");
            var inAttribute = AddTypeRef(Runtime, "System.Runtime.InteropServices", "InAttribute");

            var spanSignature = new BlobBuilder();
            new BlobEncoder(spanSignature).TypeSpecificationSignature().GenericInstantiation(span, 1, true).AddArgument().Char();
            var charSpan = Metadata.AddTypeSpecification(Metadata.GetOrAddBlob(spanSignature));

            var convertSignature = new BlobBuilder();
            new BlobEncoder(convertSignature).MethodSignature().Parameters(1,
                r => r.Type().GenericInstantiation(span, 1, true).AddArgument().Char(),
                p => p.AddParameter().Type().String());
            var convert = Metadata.AddMemberReference(AddTypeRef(Runtime, "System", "String"),
                Metadata.GetOrAddString("op_Implicit"),
                Metadata.GetOrAddBlob(convertSignature));

            var getSignature = new BlobBuilder();
            new BlobEncoder(getSignature).MethodSignature(isInstanceMethod: true).Parameters(1,
                r =>
                {
                    if (modifier)
                        r.CustomModifiers().AddModifier(inAttribute, false);

                    r.Type(isByRef: true).GenericTypeParameter(0);
                },
                p => p.AddParameter().Type().Int32());
            var getItem = Metadata.AddMemberReference(charSpan,
                Metadata.GetOrAddString("get_Item"),
                Metadata.GetOrAddBlob(getSignature));

            var locals = new BlobBuilder();
            var localEncoder = new BlobEncoder(locals).LocalVariableSignature(2);
            localEncoder.AddVariable().Type().GenericInstantiation(span, 1, true).AddArgument().Char();
            localEncoder.AddVariable().Type(isByRef: true).Char();

            var code = new InstructionEncoder(new BlobBuilder());
            code.LoadString(Metadata.GetOrAddUserString("test"));
            code.Call(convert);
            code.StoreLocal(0);
            code.LoadLocalAddress(0);
            code.LoadConstantI4(0);
            code.OpCode(ILOpCode.Call);
            code.Token(getItem);
            encode(code);
            code.OpCode(ILOpCode.Pop);
            code.OpCode(ILOpCode.Ret);

            var methodSignature = new BlobBuilder();
            new BlobEncoder(methodSignature).MethodSignature().Parameters(0, r => r.Void(), _ => { });

            Metadata.AddMethodDefinition(MethodAttributes.Public | MethodAttributes.Static,
                MethodImplAttributes.IL,
                Metadata.GetOrAddString("Access"),
                Metadata.GetOrAddBlob(methodSignature),
                new MethodBodyStreamEncoder(_il).AddMethodBody(code,
                    localVariablesSignature: Metadata.AddStandaloneSignature(Metadata.GetOrAddBlob(locals))),
                default);
        }

        public Stream Build()
        {
            var firstField = MetadataTokens.FieldDefinitionHandle(1);
            var firstMethod = MetadataTokens.MethodDefinitionHandle(1);

            Metadata.AddTypeDefinition(default, default, GetString("<Module>"), default, firstField, firstMethod);

            for (var i = 0; i < _types.Count; i++)
            {
                var (ns, name, baseType, fields) = _types[i];
                var nested = _nested.Any(n => MetadataTokens.GetRowNumber(n.Nested) == i + 2);
                var fieldStart = MetadataTokens.FieldDefinitionHandle(Metadata.GetRowCount(TableIndex.Field) + 1);

                foreach (var (fieldName, signature, attributes) in fields)
                {
                    Metadata.AddFieldDefinition(attributes,
                        Metadata.GetOrAddString(fieldName),
                        Metadata.GetOrAddBlob(signature));
                }

                Metadata.AddTypeDefinition(
                    nested ? TypeAttributes.NestedPublic : TypeAttributes.Public,
                    GetString(ns),
                    Metadata.GetOrAddString(name),
                    baseType,
                    fieldStart,
                    firstMethod);
            }

            foreach (var (nested, enclosing) in _nested)
            {
                Metadata.AddNestedType(nested, enclosing);
            }

            var blob = new BlobBuilder();
            new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(Metadata), _il)
                .Serialize(blob);

            var stream = new MemoryStream();
            blob.WriteContentTo(stream);
            stream.Position = 0;
            return stream;
        }

        private StringHandle GetString(string value)
        {
            return value == "" ? default : Metadata.GetOrAddString(value);
        }
    }
}
