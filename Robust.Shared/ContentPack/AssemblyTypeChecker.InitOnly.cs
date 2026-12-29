using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using ILVerify;

namespace Robust.Shared.ContentPack
{
    internal sealed partial class AssemblyTypeChecker
    {
        /// <summary>
        /// Find writes to readonly fields of other assemblies. We have to ignore ILVerify's InitOnly error for this.
        /// </summary>
        /// <remarks>
        /// Taking an address of a readonly field is allowed; CheckReadOnlyRefs tracks writes through the address.
        /// </remarks>
        private static void CheckInitOnlyWrites(
            PEReader peReader,
            MetadataReader reader,
            List<(MemberReferenceHandle handle, MMemberRef parsed)> members,
            IResolver resolver,
            ConcurrentBag<SandboxError> errors)
        {
            var typeResolver = new TypeDefResolver(resolver);
            var initOnly = new HashSet<EntityHandle>();
            foreach (var (handle, member) in members)
            {
                if (member is MMemberRefField field && IsExternalInitOnly(typeResolver, field))
                    initOnly.Add(handle);
            }

            if (initOnly.Count == 0)
                return;

            foreach (var methodHandle in reader.MethodDefinitions)
            {
                var method = reader.GetMethodDefinition(methodHandle);
                if (method.RelativeVirtualAddress == 0)
                    continue;

                var ilReader = new ILReader(peReader.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!);
                while (ilReader.MoveNext(out var instruction))
                {
                    if (instruction.OpCode is not (ILOpCode.Stfld or ILOpCode.Stsfld))
                        continue;

                    var token = MetadataTokens.EntityHandle((int) instruction.Argument);
                    if (initOnly.Contains(token))
                    {
                        errors.Add(new SandboxError(
                            $"Writing to external readonly fields is not allowed: {DisplayHandle(reader, token)} in {FormatMethodName(reader, method)}"));
                    }
                }
            }
        }

        private static bool IsExternalInitOnly(TypeDefResolver resolver, MMemberRefField field)
        {
            var parent = field.ParentType is MTypeGeneric generic ? generic.GenericType : field.ParentType;
            if (parent is not MTypeReferenced referenced || !resolver.TryResolve(referenced, out var reader, out var typeDef))
                return false;

            foreach (var handle in reader.GetTypeDefinition(typeDef).GetFields())
            {
                var fieldDef = reader.GetFieldDefinition(handle);
                // Same-name fields with different signatures are legal in metadata. Check all
                // matching signatures, conservatively treating ambiguous matches as readonly.
                if ((fieldDef.Attributes & FieldAttributes.InitOnly) != 0
                    && reader.StringComparer.Equals(fieldDef.Name, field.Name)
                    && FieldSignatureMatches(reader, fieldDef, field, substituteGenericArguments: true))
                    return true;
            }

            return false;
        }
    }
}
