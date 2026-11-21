// RefCheck: does ReConfig.dll fit a game's libraries? Reads metadata only (nothing is loaded or run).
//   dotnet run -- check <ReConfig.dll> <dir>...    every type and member ReConfig references must exist in the
//                                                  assemblies in the dirs (a game's <Game>_Data/Managed folder and
//                                                  BepInEx/core); exit code 1 and a list if any is missing
//   dotnet run -- list  <ReConfig.dll> <asmRegex>  the types and members ReConfig uses from matching assemblies
//   dotnet run -- dump  <assembly.dll> <typeRegex> members of matching types, with signatures
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

if (args[0] == "dump") { Dump(args[1], new Regex(args[2])); return 0; }
if (args[0] == "list") { ListRefs(args[1], new Regex(args[2])); return 0; }
return Check(args[1], args.Skip(2).ToArray());

static void Dump(string path, Regex rx)
{
    var pe = new PEReader(File.OpenRead(path)); var md = pe.GetMetadataReader();
    var prov = new SigProvider(md);
    foreach (var th in md.TypeDefinitions)
    {
        var t = md.GetTypeDefinition(th);
        var name = Names.Full(md, th);
        if (!rx.IsMatch(name)) continue;
        Console.WriteLine($"type {name} : {(t.BaseType.IsNil ? "" : Names.Of(md, t.BaseType))} [{t.Attributes}]");
        foreach (var fh in t.GetFields()) { var f = md.GetFieldDefinition(fh); Console.WriteLine($"  field {md.GetString(f.Name)} : {f.DecodeSignature(prov, null)} [{f.Attributes}]"); }
        foreach (var mh in t.GetMethods()) { var m = md.GetMethodDefinition(mh); var s = m.DecodeSignature(prov, null); Console.WriteLine($"  method {md.GetString(m.Name)}({string.Join(", ", s.ParameterTypes)}) : {s.ReturnType} [{m.Attributes}] {(m.ImplAttributes)}"); }
        foreach (var ph in t.GetProperties()) { var p = md.GetPropertyDefinition(ph); Console.WriteLine($"  property {md.GetString(p.Name)}"); }
    }
}

static void ListRefs(string path, Regex asmRx)
{
    var md = new PEReader(File.OpenRead(path)).GetMetadataReader();
    var prov = new SigProvider(md);
    string AsmOf(TypeReferenceHandle h)
    {
        var tr = md.GetTypeReference(h);
        while (tr.ResolutionScope.Kind == HandleKind.TypeReference) tr = md.GetTypeReference((TypeReferenceHandle)tr.ResolutionScope);
        return tr.ResolutionScope.Kind == HandleKind.AssemblyReference ? md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)tr.ResolutionScope).Name) : "?";
    }
    var lines = new SortedSet<string>();
    foreach (var trh in md.TypeReferences) if (asmRx.IsMatch(AsmOf(trh))) lines.Add("type   " + Names.Of(md, trh) + "  [" + AsmOf(trh) + "]");
    foreach (var mrh in md.MemberReferences)
    {
        var mr = md.GetMemberReference(mrh);
        if (mr.Parent.Kind != HandleKind.TypeReference) continue;
        var pt = (TypeReferenceHandle)mr.Parent;
        if (!asmRx.IsMatch(AsmOf(pt))) continue;
        var n = md.GetString(mr.Name);
        if (mr.GetKind() == MemberReferenceKind.Method) { var sg = mr.DecodeMethodSignature(prov, null); lines.Add("member " + Names.Of(md, pt) + "::" + n + "(" + string.Join(", ", sg.ParameterTypes) + ")"); }
        else lines.Add("field  " + Names.Of(md, pt) + "::" + n);
    }
    foreach (var l in lines) Console.WriteLine(l);
}

static int Check(string plugin, string[] dirs)
{
    // Index every assembly in the dirs: name -> reader.
    var asms = new Dictionary<string, MetadataReader>(StringComparer.OrdinalIgnoreCase);
    foreach (var d in dirs)
        foreach (var f in Directory.GetFiles(d, "*.dll"))
        {
            try
            {
                var pe = new PEReader(File.OpenRead(f));
                if (!pe.HasMetadata) continue;
                var r = pe.GetMetadataReader();
                if (!r.IsAssembly) continue;
                var n = r.GetString(r.GetAssemblyDefinition().Name);
                if (!asms.ContainsKey(n)) asms[n] = r;
            }
            catch { }
        }
    var pmd = new PEReader(File.OpenRead(plugin)).GetMetadataReader();
    var prov = new SigProvider(pmd);
    int missing = 0, checkedRefs = 0;
    var optional = new[] { "Unity.InputSystem" };

    (MetadataReader, TypeDefinitionHandle)? Resolve(MetadataReader md, TypeReferenceHandle trh, int depth = 0)
    {
        var tr = md.GetTypeReference(trh);
        var ns = md.GetString(tr.Namespace); var name = md.GetString(tr.Name);
        if (tr.ResolutionScope.Kind == HandleKind.TypeReference)
        {
            var outer = Resolve(md, (TypeReferenceHandle)tr.ResolutionScope, depth);
            if (outer == null) return null;
            var (om, oth) = outer.Value;
            foreach (var nh in om.GetTypeDefinition(oth).GetNestedTypes())
                if (om.GetString(om.GetTypeDefinition(nh).Name) == name) return (om, nh);
            return null;
        }
        if (tr.ResolutionScope.Kind != HandleKind.AssemblyReference) return null;
        var an = md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)tr.ResolutionScope).Name);
        return FindIn(an, ns, name, depth);
    }
    var typeIndex = new Dictionary<string, Dictionary<string, TypeDefinitionHandle>>(StringComparer.OrdinalIgnoreCase);
    var fwdIndex = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    (MetadataReader, TypeDefinitionHandle)? FindIn(string asm, string ns, string name, int depth)
    {
        if (depth > 8 || !asms.TryGetValue(asm, out var r)) return null;
        if (!typeIndex.TryGetValue(asm, out var idx))
        {
            idx = new Dictionary<string, TypeDefinitionHandle>();
            foreach (var th in r.TypeDefinitions)
            {
                var t = r.GetTypeDefinition(th);
                if (t.GetDeclaringType().IsNil) idx[r.GetString(t.Namespace) + "." + r.GetString(t.Name)] = th;
            }
            typeIndex[asm] = idx;
            var fw = new Dictionary<string, string>();
            foreach (var eh in r.ExportedTypes)
            {
                var e = r.GetExportedType(eh);
                if (e.Implementation.Kind == HandleKind.AssemblyReference)
                    fw[r.GetString(e.Namespace) + "." + r.GetString(e.Name)] = r.GetString(r.GetAssemblyReference((AssemblyReferenceHandle)e.Implementation).Name);
            }
            fwdIndex[asm] = fw;
        }
        var key = ns + "." + name;
        if (idx.TryGetValue(key, out var h)) return (r, h);
        if (fwdIndex[asm].TryGetValue(key, out var target)) return FindIn(target, ns, name, depth + 1);
        return null;
    }
    bool IsOptional(TypeReferenceHandle h)
    {
        var tr = pmd.GetTypeReference(h);
        while (tr.ResolutionScope.Kind == HandleKind.TypeReference) tr = pmd.GetTypeReference((TypeReferenceHandle)tr.ResolutionScope);
        if (tr.ResolutionScope.Kind != HandleKind.AssemblyReference) return false;
        var an = pmd.GetString(pmd.GetAssemblyReference((AssemblyReferenceHandle)tr.ResolutionScope).Name);
        return optional.Contains(an);
    }

    var unresolvedTypes = new HashSet<string>();
    foreach (var trh in pmd.TypeReferences)
    {
        checkedRefs++;
        if (Resolve(pmd, trh) == null)
        {
            var label = Names.Of(pmd, trh) + (IsOptional(trh) ? "  (optional assembly)" : "");
            unresolvedTypes.Add(label);
            if (!IsOptional(trh)) missing++;
        }
    }
    foreach (var t in unresolvedTypes.OrderBy(x => x)) Console.WriteLine("MISSING TYPE   " + t);

    foreach (var mrh in pmd.MemberReferences)
    {
        var mr = pmd.GetMemberReference(mrh);
        TypeReferenceHandle parentRef;
        if (mr.Parent.Kind == HandleKind.TypeReference) parentRef = (TypeReferenceHandle)mr.Parent;
        else if (mr.Parent.Kind == HandleKind.TypeSpecification)
        {
            var br = pmd.GetBlobReader(pmd.GetTypeSpecification((TypeSpecificationHandle)mr.Parent).Signature);
            if (br.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance) continue;
            br.ReadSignatureTypeCode();
            var h = br.ReadTypeHandle();
            if (h.Kind != HandleKind.TypeReference) continue;
            parentRef = (TypeReferenceHandle)h;
        }
        else continue;
        checkedRefs++;
        var res = Resolve(pmd, parentRef);
        if (res == null) continue; // already reported
        var (tmd, tdh) = res.Value;
        var name = pmd.GetString(mr.Name);
        string want;
        bool found = false;
        if (mr.GetKind() == MemberReferenceKind.Method)
        {
            var s = mr.DecodeMethodSignature(prov, null);
            want = Names.Of(pmd, parentRef) + "::" + name + "(" + string.Join(", ", s.ParameterTypes) + ") : " + s.ReturnType;
            var tprov = new SigProvider(tmd);
            // Walk the type and its bases (a member ref can name a derived type).
            var cur = (tmd, tdh);
            for (var guard = 0; guard < 16 && !found; guard++)
            {
                var (cm, ch) = cur;
                var cp = new SigProvider(cm);
                foreach (var mh in cm.GetTypeDefinition(ch).GetMethods())
                {
                    var m = cm.GetMethodDefinition(mh);
                    if (cm.GetString(m.Name) != name) continue;
                    var ms = m.DecodeSignature(cp, null);
                    if (ms.ParameterTypes.Length != s.ParameterTypes.Length || ms.GenericParameterCount != s.GenericParameterCount) continue;
                    if (Norm(ms.ReturnType) == Norm(s.ReturnType) && ms.ParameterTypes.Select(Norm).SequenceEqual(s.ParameterTypes.Select(Norm))) { found = true; break; }
                }
                var bt = cm.GetTypeDefinition(ch).BaseType;
                if (found || bt.IsNil) break;
                if (bt.Kind == HandleKind.TypeDefinition) cur = (cm, (TypeDefinitionHandle)bt);
                else if (bt.Kind == HandleKind.TypeReference) { var r2 = Resolve(cm, (TypeReferenceHandle)bt); if (r2 == null) break; cur = r2.Value; }
                else if (bt.Kind == HandleKind.TypeSpecification)
                {
                    var br = cm.GetBlobReader(cm.GetTypeSpecification((TypeSpecificationHandle)bt).Signature);
                    if (br.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance) break;
                    br.ReadSignatureTypeCode(); var h2 = br.ReadTypeHandle();
                    if (h2.Kind == HandleKind.TypeDefinition) cur = (cm, (TypeDefinitionHandle)h2);
                    else { var r3 = Resolve(cm, (TypeReferenceHandle)h2); if (r3 == null) break; cur = r3.Value; }
                }
                else break;
            }
        }
        else
        {
            want = Names.Of(pmd, parentRef) + "::" + name + " (field)";
            var cur = (tmd, tdh);
            for (var guard = 0; guard < 16 && !found; guard++)
            {
                var (cm, ch) = cur;
                foreach (var fh in cm.GetTypeDefinition(ch).GetFields())
                    if (cm.GetString(cm.GetFieldDefinition(fh).Name) == name) { found = true; break; }
                var bt = cm.GetTypeDefinition(ch).BaseType;
                if (found || bt.IsNil || bt.Kind != HandleKind.TypeReference) break;
                var r2 = Resolve(cm, (TypeReferenceHandle)bt); if (r2 == null) break; cur = r2.Value;
            }
        }
        if (!found)
        {
            var opt = IsOptional(parentRef);
            Console.WriteLine("MISSING MEMBER " + want + (opt ? "  (optional assembly)" : ""));
            if (!opt) missing++;
        }
    }
    Console.WriteLine($"{checkedRefs} references checked, {missing} missing.");
    return missing == 0 ? 0 : 1;
}

// Generic method/type params compare by position; class/valuetype names compare by full name.
static string Norm(string s) => s;

static class Names
{
    public static string Full(MetadataReader md, TypeDefinitionHandle h)
    {
        var t = md.GetTypeDefinition(h);
        if (!t.GetDeclaringType().IsNil) return Full(md, t.GetDeclaringType()) + "/" + md.GetString(t.Name);
        var ns = md.GetString(t.Namespace);
        return (ns.Length > 0 ? ns + "." : "") + md.GetString(t.Name);
    }
    public static string Of(MetadataReader md, EntityHandle h)
    {
        switch (h.Kind)
        {
            case HandleKind.TypeDefinition: return Full(md, (TypeDefinitionHandle)h);
            case HandleKind.TypeReference:
            {
                var t = md.GetTypeReference((TypeReferenceHandle)h);
                if (t.ResolutionScope.Kind == HandleKind.TypeReference) return Of(md, (TypeReferenceHandle)t.ResolutionScope) + "/" + md.GetString(t.Name);
                var ns = md.GetString(t.Namespace);
                return (ns.Length > 0 ? ns + "." : "") + md.GetString(t.Name);
            }
        }
        return "?";
    }
}

sealed class SigProvider : ISignatureTypeProvider<string, object>
{
    private readonly MetadataReader _md;
    public SigProvider(MetadataReader md) { _md = md; }
    public string GetArrayType(string e, ArrayShape s) => e + "[" + new string(',', s.Rank - 1) + "]";
    public string GetByReferenceType(string e) => e + "&";
    public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
    public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
    public string GetGenericMethodParameter(object c, int i) => "!!" + i;
    public string GetGenericTypeParameter(object c, int i) => "!" + i;
    public string GetModifiedType(string m, string u, bool r) => u;
    public string GetPinnedType(string e) => e;
    public string GetPointerType(string e) => e + "*";
    public string GetPrimitiveType(PrimitiveTypeCode c) => c.ToString();
    public string GetSZArrayType(string e) => e + "[]";
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => Names.Full(r, h);
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => Names.Of(r, h);
    public string GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte k) => "spec";
}
