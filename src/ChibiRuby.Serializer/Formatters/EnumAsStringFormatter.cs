using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ChibiRuby.Serializer;

public class EnumAsStringFormatter<T> : IMRubyValueFormatter<T> where T : struct, Enum
{
    class EnumSymbolTable(
        Dictionary<Symbol, T> values,
        Dictionary<T, Symbol> symbols)
    {
        public Dictionary<Symbol, T> Values => values;
        public Dictionary<T, Symbol> Symbols => symbols;

        public static EnumSymbolTable Create(MRubyState mrb)
        {
            var values = new Dictionary<Symbol, T>();
            var symbols = new Dictionary<T, Symbol>();

#if NETSTANDARD2_1
            var csharpNames = Enum.GetNames(typeof(T));
            var csharpValues = (T[])Enum.GetValues(typeof(T));
#else
            var csharpNames = Enum.GetNames<T>();
            var csharpValues = Enum.GetValues<T>();
#endif
            var maxNameLength = 0;
            foreach (var n in csharpNames)
            {
                if (n.Length > maxNameLength) maxNameLength = n.Length;
            }
            Span<byte> nameUtf8 = stackalloc byte[maxNameLength];
            Span<byte> underscoreNameUtf8 = stackalloc byte[maxNameLength * 2];
            for (var i = 0; i < csharpNames.Length; i++)
            {
                var csharpName = csharpNames[i];
                var nameSpan = nameUtf8[..csharpName.Length];
                System.Text.Encoding.UTF8.GetBytes(csharpName, nameSpan);
                var underscoreSpan = underscoreNameUtf8[..(csharpName.Length * 2)];
                NamingConventionMutator.SnakeCase.TryMutate(nameSpan, underscoreSpan, out var written);

                var symbol = mrb.Intern(underscoreNameUtf8[..written]);
                values.Add(symbol, csharpValues[i]);
                symbols.Add(csharpValues[i], symbol);
            }
            return new EnumSymbolTable(values, symbols);
        }
    }

    // Symbols are interned per state, so the table is cached per state. The keys must be weak:
    // statics outlive the states (notably in Unity without domain reload), and a strong
    // reference here would keep every state that ever touched this enum alive.
    static readonly ConditionalWeakTable<MRubyState, EnumSymbolTable> Cache = new();

    public MRubyValue Serialize(T value, MRubyState mrb, MRubyValueSerializerOptions options)
    {
        var table = Cache.GetValue(mrb, EnumSymbolTable.Create);
        return table.Symbols[value];
    }

    public T Deserialize(MRubyValue value, MRubyState mrb, MRubyValueSerializerOptions options)
    {
        var table = Cache.GetValue(mrb, EnumSymbolTable.Create);
        MRubySerializationException.ThrowIfTypeMismatch(value, MRubyVType.Symbol, state: mrb);
        if (table.Values.TryGetValue(value.SymbolValue, out var result))
        {
            return result;
        }
        throw new MRubySerializationException($"Cannot convert to enum `{typeof(T)}` from symbol `{mrb.Stringify(value)}`");
    }
}