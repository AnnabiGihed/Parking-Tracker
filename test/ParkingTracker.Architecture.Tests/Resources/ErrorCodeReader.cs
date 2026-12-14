using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ParkingTracker.Architecture.Tests.Resources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads the error codes that C# sources declare, from the syntax alone (ADR-0044, section 5): the first argument of every <c>static readonly Error</c> field of a class whose name ends in <c>Errors</c>, whether it is a string literal or the name of a <c>const string</c> field declared in the same set of sources. The API is not referenced, so the test that uses it needs no build of the scanned projects.
/// </summary>
public static class ErrorCodeReader
{
	#region Public Methods
	/// <summary>
	/// Reads the codes of the errors declared in a set of sources.
	/// </summary>
	/// <param name="sources">The text of the C# files.</param>
	/// <returns>The distinct codes, in order of appearance.</returns>
	public static IReadOnlyList<string> Read(IEnumerable<string> sources)
	{
		var roots = sources.Select(source => CSharpSyntaxTree.ParseText(source).GetRoot()).ToList();
		var constants = roots
			.SelectMany(root => root.DescendantNodes().OfType<FieldDeclarationSyntax>())
			.Where(field => field.Modifiers.Any(SyntaxKind.ConstKeyword))
			.SelectMany(field => field.Declaration.Variables)
			.Where(variable => variable.Initializer?.Value is LiteralExpressionSyntax)
			.GroupBy(variable => variable.Identifier.Text, StringComparer.Ordinal)
			.ToDictionary(group => group.Key, group => ((LiteralExpressionSyntax)group.First().Initializer!.Value).Token.ValueText, StringComparer.Ordinal);

		var codes = new List<string>();
		foreach (var root in roots)
		{
			foreach (var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(IsErrorField))
			{
				var code = ReadFirstArgument(field, constants);
				if (code is not null && !codes.Contains(code, StringComparer.Ordinal))
				{
					codes.Add(code);
				}
			}
		}

		return codes;
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Tells whether a field is a <c>static readonly Error</c> of a class named like <c>*Errors</c>.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns><see langword="true"/> for an error declaration.</returns>
	private static bool IsErrorField(FieldDeclarationSyntax field)
	{
		return field.Modifiers.Any(SyntaxKind.StaticKeyword)
			&& field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)
			&& string.Equals(field.Declaration.Type.ToString().Split('.')[^1], "Error", StringComparison.Ordinal)
			&& field.Parent is ClassDeclarationSyntax owner
			&& owner.Identifier.Text.EndsWith("Errors", StringComparison.Ordinal);
	}

	/// <summary>
	/// Reads the code, the first argument of <c>new(...)</c> or <c>new Error(...)</c>.
	/// </summary>
	/// <param name="field">The error field.</param>
	/// <param name="constants">The string constants of the sources by name.</param>
	/// <returns>The code, or <see langword="null"/> when the initializer is not a creation with a code that can be read.</returns>
	private static string? ReadFirstArgument(FieldDeclarationSyntax field, Dictionary<string, string> constants)
	{
		var arguments = field.Declaration.Variables[0].Initializer?.Value switch
		{
			ImplicitObjectCreationExpressionSyntax implicitCreation => implicitCreation.ArgumentList,
			ObjectCreationExpressionSyntax creation => creation.ArgumentList,
			_ => null,
		};

		return arguments?.Arguments.FirstOrDefault()?.Expression switch
		{
			LiteralExpressionSyntax literal => literal.Token.ValueText,
			IdentifierNameSyntax name when constants.TryGetValue(name.Identifier.Text, out var value) => value,
			MemberAccessExpressionSyntax member when constants.TryGetValue(member.Name.Identifier.Text, out var value) => value,
			_ => null,
		};
	}
	#endregion
}
