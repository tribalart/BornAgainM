// Converts Cpp2IL dummy dlls (cpp2il_out, with Cpp2ILInjected attributes) into the files
// Il2CppDumper used to produce for tools/gamemap:
//   dump.cs            (same text layout, parsed by build_types.py)
//   script.json        (ScriptMethod + Addresses, applied by tools/ghidra/apply_names.py)
//   stringliteral.json (empty: string literal addresses are not available from Cpp2IL)
// Vtable slots are not in the dummy dlls: they are recomputed from the type hierarchy.
// Usage: cpp2il_dump <cpp2il_out dir> <GameAssembly.dll> <out dir> [--iface-last]
using System.Text;
using System.Text.Json;
using Mono.Cecil;

class Program
{
    static bool IfaceFirst = true;

    static int Main(string[] args)
    {
        string inDir = args[0], gameAsm = args[1], outDir = args[2];
        if (args.Contains("--iface-last")) IfaceFirst = false;
        Directory.CreateDirectory(outDir);
        ulong imageBase = ReadImageBase(gameAsm);

        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(inDir);
        var rp = new ReaderParameters { AssemblyResolver = resolver };
        var asms = Directory.GetFiles(inDir, "*.dll").OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Select(p => { try { return AssemblyDefinition.ReadAssembly(p, rp); } catch { return null; } })
            .Where(a => a != null).ToList();
        // mscorlib first, like Il2CppDumper image 0
        asms = asms.OrderBy(a => a.Name.Name == "mscorlib" ? 0 : 1).ToList();

        var sb = new StringBuilder();
        int idx = 0;
        var firstIdx = new List<(string, int)>();
        var typeLists = new List<List<TypeDefinition>>();
        foreach (var a in asms)
        {
            var list = new List<TypeDefinition>();
            foreach (var t in a.MainModule.Types) AddRec(t, list);
            firstIdx.Add((a.Name.Name, idx));
            typeLists.Add(list);
            idx += list.Count;
        }
        for (int i = 0; i < firstIdx.Count; i++)
            sb.Append($"// Image {i}: {firstIdx[i].Item1}.dll - {firstIdx[i].Item2}\n");
        sb.Append('\n');

        var methods = new List<object>();
        var addrs = new SortedSet<ulong>();
        idx = 0;
        foreach (var list in typeLists)
            foreach (var t in list)
                WriteType(sb, t, idx++, methods, addrs);

        File.WriteAllText(Path.Combine(outDir, "dump.cs"), sb.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "script.json"),
            JsonSerializer.Serialize(new { ScriptMethod = methods, Addresses = addrs.ToList() }), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "stringliteral.json"), "[]");
        Console.WriteLine($"images={asms.Count} types={idx} methods={methods.Count} imageBase=0x{imageBase:X}");
        ImageBase = imageBase;
        return 0;
    }

    static ulong ImageBase;

    static ulong ReadImageBase(string pe)
    {
        using var br = new BinaryReader(File.OpenRead(pe));
        br.BaseStream.Position = 0x3C;
        int peOff = br.ReadInt32();
        br.BaseStream.Position = peOff + 24;
        ushort magic = br.ReadUInt16();
        br.BaseStream.Position = peOff + 24 + (magic == 0x20B ? 24 : 28);
        ImageBase = magic == 0x20B ? br.ReadUInt64() : br.ReadUInt32();
        return ImageBase;
    }

    static void AddRec(TypeDefinition t, List<TypeDefinition> list)
    {
        if (t.Name == "<Module>") return;
        list.Add(t);
        foreach (var n in t.NestedTypes) AddRec(n, list);
    }

    // ---------- names ----------
    static readonly Dictionary<string, string> Prim = new()
    {
        ["System.Void"] = "void", ["System.Boolean"] = "bool", ["System.Byte"] = "byte", ["System.SByte"] = "sbyte",
        ["System.Int16"] = "short", ["System.UInt16"] = "ushort", ["System.Int32"] = "int", ["System.UInt32"] = "uint",
        ["System.Int64"] = "long", ["System.UInt64"] = "ulong", ["System.Single"] = "float", ["System.Double"] = "double",
        ["System.Char"] = "char", ["System.String"] = "string", ["System.Object"] = "object",
        ["System.IntPtr"] = "IntPtr", ["System.UIntPtr"] = "UIntPtr", ["System.Decimal"] = "decimal",
    };

    static string Strip(string n) { int i = n.IndexOf('`'); return i < 0 ? n : n[..i]; }

    static string Fmt(TypeReference t)
    {
        switch (t)
        {
            case ByReferenceType br: return Fmt(br.ElementType);
            case PointerType pt: return Fmt(pt.ElementType) + "*";
            case ArrayType at: return Fmt(at.ElementType) + "[" + new string(',', at.Rank - 1) + "]";
            case RequiredModifierType rm: return Fmt(rm.ElementType);
            case OptionalModifierType om: return Fmt(om.ElementType);
            case GenericParameter gp: return gp.Name;
            case GenericInstanceType gi:
                return NestedName(gi.ElementType, false) + "<" + string.Join(", ", gi.GenericArguments.Select(Fmt)) + ">";
        }
        if (Prim.TryGetValue(t.FullName, out var p)) return p;
        return NestedName(t, true);
    }

    static string NestedName(TypeReference t, bool withParams)
    {
        string n = Strip(t.Name);
        if (withParams && t.HasGenericParameters && t.DeclaringType == null)
            n += "<" + string.Join(", ", t.GenericParameters.Select(g => g.Name)) + ">";
        return t.DeclaringType != null ? NestedName(t.DeclaringType, false) + "." + n : n;
    }

    static string DeclName(TypeDefinition t)
    {
        string n = Strip(t.Name);
        var own = t.GenericParameters.Where(g => t.DeclaringType == null || !t.DeclaringType.GenericParameters.Any(d => d.Name == g.Name)).ToList();
        if (own.Count > 0) n += "<" + string.Join(", ", own.Select(g => g.Name)) + ">";
        return t.DeclaringType != null ? DeclName(t.DeclaringType) + "." + n : n;
    }

    static string RootNs(TypeDefinition t) { while (t.DeclaringType != null) t = t.DeclaringType; return t.Namespace; }

    // ---------- attributes ----------
    static string Attr(ICustomAttributeProvider p, string attr, string field)
    {
        foreach (var ca in p.CustomAttributes)
            if (ca.AttributeType.Name == attr)
            {
                foreach (var f in ca.Fields) if (f.Name == field) return f.Argument.Value as string;
                foreach (var f in ca.Properties) if (f.Name == field) return f.Argument.Value as string;
            }
        return null;
    }

    static ulong ParseHex(string s) => s == null ? 0 : Convert.ToUInt64(s.StartsWith("0x") ? s[2..] : s, 16);

    // ---------- vtable slots ----------
    class VT { public List<MethodDefinition> Slots = new(); public Dictionary<string, int> Ifaces = new(); public Dictionary<MethodDefinition, int> Own = new(); }
    static readonly Dictionary<TypeDefinition, VT> Vts = new();

    static TypeDefinition Res(TypeReference r) { try { return r?.Resolve(); } catch { return null; } }

    static string Sig(MethodDefinition m) =>
        m.Name + "(" + string.Join(",", m.Parameters.Select(p => p.ParameterType is GenericParameter gp ? "!" + gp.Position : Fmt(p.ParameterType))) + ")";

    static IEnumerable<TypeDefinition> AllIfaces(TypeDefinition t)
    {
        var seen = new List<TypeDefinition>();
        void Add(TypeDefinition i)
        {
            if (i == null || seen.Contains(i)) return;
            seen.Add(i);
            foreach (var b in i.Interfaces) Add(Res(b.InterfaceType));
        }
        foreach (var i in t.Interfaces) Add(Res(i.InterfaceType));
        return seen;
    }

    static VT GetVt(TypeDefinition t)
    {
        if (Vts.TryGetValue(t, out var v)) return v;
        v = new VT();
        Vts[t] = v; // cycle guard
        if (t.IsInterface)
        {
            foreach (var m in t.Methods.Where(m => m.IsVirtual)) { v.Own[m] = v.Slots.Count; v.Slots.Add(m); }
            return v;
        }
        var b = Res(t.BaseType);
        if (b != null && b != t)
        {
            var bv = GetVt(b);
            v.Slots.AddRange(bv.Slots);
            foreach (var kv in bv.Ifaces) v.Ifaces[kv.Key] = kv.Value;
        }
        void Ifaces()
        {
            foreach (var i in AllIfaces(t))
            {
                if (v.Ifaces.ContainsKey(i.FullName)) continue;
                v.Ifaces[i.FullName] = v.Slots.Count;
                foreach (var _ in i.Methods.Where(m => m.IsVirtual)) v.Slots.Add(null);
            }
        }
        if (IfaceFirst) Ifaces();
        foreach (var m in t.Methods.Where(m => m.IsVirtual))
        {
            int slot = -1;
            if (!m.IsNewSlot)
            {
                string s = Sig(m);
                for (int i = v.Slots.Count - 1; i >= 0 && slot < 0; i--)
                    if (v.Slots[i] != null && v.Slots[i].Name == m.Name && !v.Slots[i].DeclaringType.IsInterface && Sig(v.Slots[i]) == s) slot = i;
                for (int i = v.Slots.Count - 1; i >= 0 && slot < 0; i--)
                    if (v.Slots[i] != null && v.Slots[i].Name == m.Name && !v.Slots[i].DeclaringType.IsInterface && v.Slots[i].Parameters.Count == m.Parameters.Count) slot = i;
            }
            else if (m.IsFinal || m.HasOverrides)
                slot = IfaceSlot(t, v, m);
            if (slot >= 0 && v.Slots[slot] != null && v.Slots[slot].DeclaringType == t) slot = -1; // already claimed here
            if (slot < 0) { slot = v.Slots.Count; v.Slots.Add(m); }
            else v.Slots[slot] = m;
            v.Own[m] = slot;
        }
        if (!IfaceFirst) Ifaces();
        return v;
    }

    // Slot of the interface method a newslot method implements (explicit .override, else name + signature).
    static int IfaceSlot(TypeDefinition t, VT v, MethodDefinition m)
    {
        foreach (var o in m.Overrides)
        {
            var it = Res(o.DeclaringType);
            if (it == null || !it.IsInterface || !v.Ifaces.TryGetValue(it.FullName, out int baseOff)) continue;
            var ims = it.Methods.Where(x => x.IsVirtual).ToList();
            int i = ims.FindIndex(x => x.Name == o.Name && x.Parameters.Count == o.Parameters.Count);
            if (i >= 0) return baseOff + i;
        }
        if (m.HasOverrides) return -1;
        string s = Sig(m);
        foreach (var it in AllIfaces(t))
        {
            if (!v.Ifaces.TryGetValue(it.FullName, out int baseOff)) continue;
            var ims = it.Methods.Where(x => x.IsVirtual).ToList();
            int i = ims.FindIndex(x => x.Name == m.Name && Sig(x) == s);
            if (i < 0) i = ims.FindIndex(x => x.Name == m.Name && x.Parameters.Count == m.Parameters.Count);
            if (i >= 0 && v.Slots[baseOff + i] == null) return baseOff + i;
        }
        return -1;
    }

    // ---------- writer ----------
    static string Access(TypeDefinition t)
    {
        if (!t.IsNested) return t.IsPublic ? "public " : "internal ";
        if (t.IsNestedPublic) return "public ";
        if (t.IsNestedPrivate) return "private ";
        if (t.IsNestedFamily) return "protected ";
        if (t.IsNestedAssembly) return "internal ";
        if (t.IsNestedFamilyOrAssembly) return "protected internal ";
        return "private protected ";
    }

    static string Access(FieldDefinition f) =>
        f.IsPublic ? "public " : f.IsPrivate ? "private " : f.IsFamily ? "protected " : f.IsAssembly ? "internal " : f.IsFamilyOrAssembly ? "protected internal " : "private protected ";

    static string Access(MethodDefinition f) =>
        f.IsPublic ? "public " : f.IsPrivate ? "private " : f.IsFamily ? "protected " : f.IsAssembly ? "internal " : f.IsFamilyOrAssembly ? "protected internal " : "private protected ";

    static string Lit(object v) => v switch
    {
        null => "null",
        string s => JsonSerializer.Serialize(s),
        char c => ((int)c).ToString(),
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => v.ToString(),
    };

    static void WriteType(StringBuilder sb, TypeDefinition t, int idx, List<object> methods, SortedSet<ulong> addrs)
    {
        sb.Append("// Namespace: ").Append(t.IsNested ? "" : t.Namespace).Append('\n');
        string kind = t.IsEnum ? "enum" : t.IsInterface ? "interface" : t.IsValueType ? "struct" : "class";
        string mods = Access(t);
        if (kind == "class")
        {
            if (t.IsAbstract && t.IsSealed) mods += "static ";
            else if (t.IsAbstract) mods += "abstract ";
            else if (t.IsSealed) mods += "sealed ";
        }
        var bases = new List<string>();
        if (kind == "class" && t.BaseType != null && t.BaseType.FullName != "System.Object") bases.Add(Fmt(t.BaseType));
        if (kind != "enum") bases.AddRange(t.Interfaces.Select(i => Fmt(i.InterfaceType)));
        sb.Append(mods).Append(kind).Append(' ').Append(DeclName(t));
        if (bases.Count > 0) sb.Append(" : ").Append(string.Join(", ", bases));
        sb.Append(" // TypeDefIndex: ").Append(idx).Append("\n{\n");

        if (t.HasFields)
        {
            sb.Append("\t// Fields\n");
            foreach (var f in t.Fields)
            {
                string fm = Access(f);
                if (f.IsLiteral) { sb.Append($"\t{fm}const {Fmt(f.FieldType)} {f.Name} = {Lit(f.Constant)};\n"); continue; }
                if (f.IsStatic) fm += "static ";
                if (f.IsInitOnly) fm += "readonly ";
                string off = Attr(f, "FieldOffsetAttribute", "Offset") ?? "0x0";
                sb.Append($"\t{fm}{Fmt(f.FieldType)} {f.Name}; // 0x{ParseHex(off):X}\n");
            }
            sb.Append('\n');
        }

        if (t.HasMethods)
        {
            VT vt = (t.IsInterface || t.Methods.Any(m => m.IsVirtual)) ? GetVt(t) : null;
            string ownerName = (RootNs(t) is { Length: > 0 } ns ? ns + "." : "") + DeclName(t);
            sb.Append("\t// Methods\n");
            foreach (var m in t.Methods)
            {
                ulong rva = ParseHex(Attr(m, "AddressAttribute", "RVA"));
                ulong off = ParseHex(Attr(m, "AddressAttribute", "Offset"));
                string slot = vt != null && m.IsVirtual && vt.Own.TryGetValue(m, out int s) ? $" Slot: {s}" : "";
                if (rva != 0)
                    sb.Append($"\t// RVA: 0x{rva:X} Offset: 0x{off:X} VA: 0x{ImageBase + rva:X}{slot}\n");
                else
                    sb.Append($"\t// RVA: 0x0 Offset: 0x0 VA: 0x0{slot}\n");
                string mm = Access(m);
                if (m.IsStatic) mm += "static ";
                if (m.IsAbstract && !t.IsInterface) mm += "abstract ";
                else if (m.IsVirtual && !t.IsInterface)
                {
                    if (!m.IsNewSlot) mm += m.IsFinal ? "sealed override " : "override ";
                    else if (!m.IsFinal) mm += "virtual ";
                }
                string gen = m.HasGenericParameters ? "<" + string.Join(", ", m.GenericParameters.Select(g => g.Name)) + ">" : "";
                string ps = string.Join(", ", m.Parameters.Select(p =>
                    (p.ParameterType is ByReferenceType ? (p.IsOut ? "out " : p.IsIn ? "in " : "ref ") : "") + Fmt(p.ParameterType) + " " + p.Name));
                sb.Append($"\t{mm}{Fmt(m.ReturnType)} {m.Name}{gen}({ps}) {{ }}\n\n");
                if (rva != 0)
                {
                    methods.Add(new { Address = rva, Name = ownerName + "$$" + m.Name, Signature = "", TypeSignature = "" });
                    addrs.Add(rva);
                }
            }
        }
        sb.Append("}\n\n");
    }
}
