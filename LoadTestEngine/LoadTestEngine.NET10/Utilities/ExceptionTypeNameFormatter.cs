using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Text;

namespace LoadTestEngine.Utilities;

internal static class ExceptionTypeNameFormatter
{
    // Keep the original name for error aggregation and the public result.
    // Parse only for display, without resolving or loading any assemblies.
    internal static string Format(string name)
    {
        if (name == null || !name.Contains("[[", StringComparison.Ordinal) ||
            !TypeName.TryParse(name, out TypeName type) || !type.IsConstructedGenericType)
            return name;

        StringBuilder builder = new();
        return AppendType(builder, type) ? builder.ToString() : name;
    }

    private static bool AppendType(StringBuilder builder, TypeName type)
    {
        if (type.IsConstructedGenericType)
        {
            var arguments = type.GetGenericArguments();
            int index = 0;
            return AppendGenericName(builder, type.GetGenericTypeDefinition(), arguments, ref index)
                && index == arguments.Length;
        }

        if (type.IsArray || type.IsPointer || type.IsByRef)
        {
            TypeName element = type.GetElementType();
            if (!AppendType(builder, element))
                return false;
            builder.Append(type.FullName.AsSpan(element.FullName.Length));
            return true;
        }

        builder.Append(type.FullName);
        return true;
    }

    private static bool AppendGenericName(StringBuilder builder, TypeName definition,
        ImmutableArray<TypeName> arguments, ref int index)
    {
        if (definition.IsNested)
        {
            if (!AppendGenericName(builder, definition.DeclaringType, arguments, ref index))
                return false;
            builder.Append('+');
        }

        string name = definition.IsNested ? definition.Name : definition.FullName;
        int marker = name.LastIndexOf('`');
        if (marker < 0)
        {
            builder.Append(name);
            return true;
        }

        if (!int.TryParse(name.AsSpan(marker + 1), out int arity) || arity <= 0 ||
            arity > arguments.Length - index)
            return false;

        builder.Append(name.AsSpan(0, marker)).Append('<');
        for (int i = 0; i < arity; ++i)
        {
            if (i > 0)
                builder.Append(", ");
            if (!AppendType(builder, arguments[index++]))
                return false;
        }
        builder.Append('>');
        return true;
    }
}
