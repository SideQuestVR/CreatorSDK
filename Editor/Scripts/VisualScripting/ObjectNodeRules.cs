using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.VisualScripting;
using UnityEngine;
using NCalc = Unity.VisualScripting.Dependencies.NCalc;

namespace BS.SDKEditor
{
    /// <summary>
    /// What the script graphs of an inventory object may use (VsObjectAllowed): the list the client has, read the same way, so a
    /// creator hears at build time what would not run. Works with Unity's own Visual Scripting.
    /// </summary>
    internal static class ObjectNodeRules
    {
        /// <summary>Nodes in one object, nested graphs counted each time they are used.</summary>
        internal const int MaxNodes = 2000;
        internal const int MaxFormula = 256;
        internal const int MaxVariables = 256;
        internal const int MaxItems = 1000;
        internal const int MaxText = 4096;

        /// <summary>What an object's variables may hold together: its text in characters, and each collection as one that is full.</summary>
        internal const int MaxKept = 1024 * 1024;
        internal const int CollectionWeight = 8192;
        internal const int VariableWeight = 16;

        /// <summary>A graph variable counts as a node, and one holding a collection as so many more.</summary>
        const int NodesPerCollection = 16;

        static readonly HashSet<string> formulaNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "null", "dt", "second" };

        static readonly HashSet<string> assets = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.AudioClip", "UnityEngine.Sprite", "UnityEngine.Texture2D",
        };

        static readonly HashSet<string> dataClasses = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.Collision", "UnityEngine.AnimationCurve", "UnityEngine.Gradient", "BS.BSUser",
        };

        static readonly HashSet<Type> collections = new HashSet<Type>
        {
            typeof(IEnumerable), typeof(ICollection), typeof(IList), typeof(IDictionary), typeof(AotList), typeof(AotDictionary), typeof(ArrayList),
        };

        static HashSet<string> listed, avatarListed;
        static HashSet<string> types, avatarTypes;

        /// <summary>Which list is read: the object list, or (inside <see cref="ForAvatars"/>) the custom avatar list.</summary>
        static bool avatars;

        /// <summary>While the result is held, the rules read the custom avatar list (VsAvatarAllowed). Editor, one thread.</summary>
        internal static IDisposable ForAvatars() => new ListScope(true);

        sealed class ListScope : IDisposable
        {
            readonly bool was;

            internal ListScope(bool avatarList)
            {
                was = avatars;
                avatars = avatarList;
            }

            public void Dispose() => avatars = was;
        }

        static HashSet<string> Listed => avatars
            ? avatarListed ??= new HashSet<string>(VsAvatarAllowed.members, StringComparer.Ordinal)
            : listed ??= new HashSet<string>(VsObjectAllowed.members, StringComparer.Ordinal);

        /// <summary>Types the list holds a member of.</summary>
        static HashSet<string> Types => avatars ? avatarTypes ??= TypesOf(VsAvatarAllowed.members) : types ??= TypesOf(VsObjectAllowed.members);

        static HashSet<string> TypesOf(string[] members)
        {
            var found = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in members)
            {
                if (!id.EndsWith(")", StringComparison.Ordinal)) continue;
                var member = id.Substring(0, id.IndexOf('('));
                found.Add(member.EndsWith("..ctor", StringComparison.Ordinal)
                    ? member.Substring(0, member.Length - "..ctor".Length)
                    : member.Substring(0, member.LastIndexOf('.')));
            }
            return found;
        }

        /// <summary>Of the nodes a graph uses, those that run only on the owner's copy (the list marks them "owner").</summary>
        internal static bool IsOwnerOnly(string id) =>
            id != null && Array.IndexOf(avatars ? VsAvatarAllowed.owner : VsObjectAllowed.owner, id) >= 0;

        internal static bool IsListed(string id) => id != null && Listed.Contains(id);

        /// <summary>How the list names a member node; null when it binds to nothing.</summary>
        internal static string MemberId(MemberUnit unit)
        {
            var member = unit.member;
            if (member?.targetType == null) return null;
            member.EnsureReflected();
            if (member.isExtension) return null;
            var id = member.targetType.FullName + "." + member.name;
            var type = unit.GetType();
            if (type == typeof(GetMember)) return id + "(Get)";
            if (type == typeof(SetMember)) return id + "(Set)";
            if (type != typeof(InvokeMember) || member.methodBase == null) return null;
            return id + "(" + string.Join(",", member.methodBase.GetParameters().Select(parameter => parameter.ParameterType.FullName)) + ")";
        }

        static bool IsWiring(IGraphElement element) =>
            element is ControlConnection || element is ValueConnection || element is InvalidConnection || element is StickyNote || element is GraphGroup;

        /// <summary>What keeps an element out of an object, named for a creator; null when nothing does.</summary>
        internal static string Problem(IGraphElement element)
        {
            if (element == null) return "A node that is missing";
            if (IsWiring(element)) return null;
            try
            {
                var type = element.GetType().FullName;
                switch (element)
                {
                    case MemberUnit memberUnit:
                        var id = MemberId(memberUnit);
                        if (!IsListed(id)) return id ?? type;
                        break;
                    case Literal literal:
                        if (!IsDataType(literal.type, 0) || !IsValue(literal.value, 0)) return "Literal of " + NameOf(literal.type);
                        break;
                    case CreateStruct createStruct:
                        if (createStruct.type == null || !createStruct.type.IsValueType || !Types.Contains(createStruct.type.FullName ?? "")) return "Create Struct of " + NameOf(createStruct.type);
                        break;
                    case Formula formula:
                        if (!IsListed(type) || !IsFormula(formula.formula)) return "Formula that uses more than its inputs (a to z), dt and second, or is over " + MaxFormula + " characters";
                        break;
                    case UnifiedVariableUnit variable:
                        if (!IsListed(type)) return type;
                        if (variable.kind != VariableKind.Flow && variable.kind != VariableKind.Graph && variable.kind != VariableKind.Object) return element.GetType().Name + " of a " + variable.kind + " variable";
                        break;
                    default:
                        if (!IsListed(type)) return type;
                        break;
                }
                if (element is IUnit unit && unit.defaultValues != null)
                {
                    foreach (var pair in unit.defaultValues)
                    {
                        if (!IsValue(pair.Value, 0)) return (element is MemberUnit member ? MemberId(member) : type) + " with an input set to " + NameOf(pair.Value is Type held ? held : pair.Value.GetType());
                    }
                }
                return null;
            }
            catch (Exception)
            {
                return element.GetType().FullName + " (couldn't be checked)";
            }
        }

        /// <summary>Plain values, flat collections of them, parts of the object, and a few kinds of asset.</summary>
        static bool IsValue(object value, int depth)
        {
            switch (value)
            {
                case null: return true;
                case string text: return text.Length <= MaxText;
                case Type type: return IsTypeValue(type);
                case GameObject _:
                case Component _: return true;
                case UnityEngine.Object unityObject: return unityObject == null || assets.Contains(unityObject.GetType().FullName ?? "");
                case IntPtr _:
                case UIntPtr _: return false;
            }
            var valueType = value.GetType();
            if (valueType.IsValueType) return IsPlain(valueType) || (valueType.Namespace ?? "").StartsWith("UnityEngine", StringComparison.Ordinal);
            if (dataClasses.Contains(valueType.FullName ?? "")) return true;
            if (depth > 0 || !(value is ICollection items) || items.Count > MaxItems) return false;
            if (value is IDictionary dictionary)
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (!IsValue(entry.Key, 1) || !IsValue(entry.Value, 1)) return false;
                }
                return true;
            }
            foreach (var item in items)
            {
                if (!IsValue(item, 1)) return false;
            }
            return true;
        }

        static bool IsPlain(Type type) => (type.IsPrimitive && type != typeof(IntPtr) && type != typeof(UIntPtr)) || type.IsEnum || type == typeof(decimal);

        /// <summary>A type a node may name (Get Component).</summary>
        static bool IsTypeValue(Type type)
        {
            while (type.IsArray) type = type.GetElementType();
            return IsPlain(type) || type == typeof(string) || Types.Contains(type.FullName ?? "");
        }

        static bool IsDataType(Type type, int depth)
        {
            if (type == null || depth > 2) return false;
            if (IsPlain(type) || type == typeof(string) || type == typeof(object) || type == typeof(Type)) return true;
            if (type.IsArray) return type.GetArrayRank() == 1 && IsDataType(type.GetElementType(), depth + 1);
            if (collections.Contains(type)) return true;
            if (type.IsGenericType)
            {
                var definition = type.GetGenericTypeDefinition();
                if (definition != typeof(List<>) && definition != typeof(Dictionary<,>) && definition != typeof(IEnumerable<>) && definition != typeof(IList<>)) return false;
                return type.GetGenericArguments().All(argument => IsDataType(argument, depth + 1));
            }
            var name = type.FullName ?? "";
            return Types.Contains(name) || assets.Contains(name) || dataClasses.Contains(name);
        }

        /// <summary>A formula may use its inputs, dt and second. Any other name is a variable looked up by name.</summary>
        internal static bool IsFormula(string formula)
        {
            if (string.IsNullOrEmpty(formula)) return true;
            if (formula.Length > MaxFormula) return false;
            try
            {
                var finder = new NameFinder();
                NCalc.Expression.Compile(formula, true)?.Accept(finder);
                return !finder.Found;
            }
            catch (Exception)
            {
                return false;
            }
        }

        sealed class NameFinder : NCalc.LogicalExpressionVisitor
        {
            public bool Found;

            public override void Visit(NCalc.TernaryExpression ternary)
            {
                ternary.LeftExpression?.Accept(this);
                ternary.MiddleExpression?.Accept(this);
                ternary.RightExpression?.Accept(this);
            }

            public override void Visit(NCalc.BinaryExpression binary)
            {
                binary.LeftExpression?.Accept(this);
                binary.RightExpression?.Accept(this);
            }

            public override void Visit(NCalc.UnaryExpression unary) => unary.Expression?.Accept(this);

            public override void Visit(NCalc.ValueExpression value) { }

            public override void Visit(NCalc.FunctionExpression function)
            {
                if (function.Expressions == null) return;
                foreach (var argument in function.Expressions) argument?.Accept(this);
            }

            public override void Visit(NCalc.IdentifierExpression identifier)
            {
                var name = identifier.Name ?? "";
                if (name.Length == 1 && ((name[0] >= 'a' && name[0] <= 'z') || (name[0] >= 'A' && name[0] <= 'Z'))) return;
                if (!formulaNames.Contains(name)) Found = true;
            }
        }

        static string NameOf(Type type) => type?.FullName ?? "a missing type";

        /// <summary>Judges what ValidateVisualScripting's walk comes past.</summary>
        internal sealed class Sink : ValidateVisualScripting.UnlistedSink
        {
            int nodes;
            long kept;

            /// <summary>"what (where)", each once.</summary>
            public List<string> Found => Uses.Select(use => use.Node + " (" + use.Where + ")").ToList();

            public override void Judge(IGraphElement element)
            {
                if (element != null && !IsWiring(element)) nodes++;
                var problem = Problem(element);
                if (problem != null) Add(problem);
                // A missing nested graph has nothing to walk.
                if (element is IGraphParentElement parent && parent.childGraph == null) Add("A nested graph that is missing");
            }

            public override void JudgeVariables(IGraph graph)
            {
                if (!(graph is FlowGraph flowGraph)) return;
                JudgeDeclarations(flowGraph.variables, "Graph variable");
                if (flowGraph.variables != null) nodes += flowGraph.variables.Sum(declaration => declaration.value is ICollection ? 1 + NodesPerCollection : 1);
                try
                {
                    foreach (var definition in flowGraph.valueInputDefinitions)
                    {
                        if (definition == null) continue;
                        if (definition.type != null && !IsDataType(definition.type, 0)) Add("A graph input of " + NameOf(definition.type));
                        if (!IsValue(definition.defaultValue, 0)) Add("What the graph input \"" + definition.key + "\" holds");
                    }
                    foreach (var definition in flowGraph.valueOutputDefinitions)
                    {
                        if (definition?.type != null && !IsDataType(definition.type, 0)) Add("A graph output of " + NameOf(definition.type));
                    }
                }
                catch (Exception)
                {
                    Add("The inputs and outputs of a nested graph (couldn't be checked)");
                }
            }

            public void JudgeDeclarations(VariableDeclarations declarations, string what)
            {
                if (declarations == null) return;
                try
                {
                    var count = 0;
                    foreach (var declaration in declarations)
                    {
                        count++;
                        kept += VariableWeight + (declaration.name?.Length ?? 0) + (declaration.value is string text ? text.Length : declaration.value is ICollection ? CollectionWeight : 0);
                        if (!IsValue(declaration.value, 0)) Add($"{what} \"{declaration.name}\" holding {NameOf(declaration.value is Type held ? held : declaration.value.GetType())}");
                    }
                    if (count > MaxVariables) Add("More than " + MaxVariables + " variables in one place");
                }
                catch (Exception)
                {
                    Add(what + "s that couldn't be checked");
                }
            }

            public override void TooDeep() => Add("Graphs nested too deep");

            /// <summary>After the last machine.</summary>
            public void End()
            {
                if (nodes > MaxNodes) Add($"{nodes:N0} nodes and graph variables in all; an object may have {MaxNodes:N0}");
                if (kept > MaxKept) Add("Variables that hold too much together");
            }
        }
    }
}
