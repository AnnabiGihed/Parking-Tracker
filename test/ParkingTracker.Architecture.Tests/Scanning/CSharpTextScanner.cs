using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Finds user texts written as C# string literals (ADR-0044, section 7): two or more words in any literal, or any letter in a literal given to a member named like a text (<c>Text</c>, <c>Title</c>, <c>Label</c>, <c>Message</c>, <c>Placeholder</c>, <c>Header</c>, <c>Body</c>). Attribute arguments, logging calls, thrown exceptions and <c>Error</c> definitions are diagnostics and are skipped. A <c>not-user-text</c> marker sits on the line of the text, or on the line above a raw string literal, whose opening line cannot carry a comment.
/// </summary>
public static class CSharpTextScanner
{
	#region Static Instances
	/// <summary>
	/// The endings of a member name that holds a text for the user.
	/// </summary>
	private static readonly string[] TextMemberSuffixes = ["Text", "Title", "Label", "Message", "Placeholder", "Header", "Body"];
	#endregion

	#region Public Methods
	/// <summary>
	/// Scans the source of a C# file; the syntax is parsed only, nothing is compiled.
	/// </summary>
	/// <param name="source">The text of the file.</param>
	/// <param name="path">The path to report in the findings.</param>
	/// <returns>The user texts found, in order of appearance.</returns>
	public static IReadOnlyList<UserTextFinding> Scan(string source, string path)
	{
		var tree = CSharpSyntaxTree.ParseText(source);
		var lines = source.Split('\n');
		var findings = new List<UserTextFinding>();

		foreach (var node in tree.GetRoot().DescendantNodes())
		{
			var finding = node switch
			{
				LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => Judge(literal, literal.Token.ValueText, literal, path, lines),
				InterpolatedStringTextSyntax part => Judge(part, part.TextToken.ValueText, part.Parent!, path, lines),
				_ => null,
			};

			if (finding is not null)
			{
				findings.Add(finding);
			}
		}

		return findings;
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Applies the rules to one literal or one literal part of an interpolated string.
	/// </summary>
	/// <param name="node">The node that holds the text.</param>
	/// <param name="text">The text value.</param>
	/// <param name="expression">The expression whose context decides the member rule.</param>
	/// <param name="path">The path to report.</param>
	/// <param name="lines">The lines of the file.</param>
	/// <returns>The finding, or <see langword="null"/> when the text is exempt or reads as no user text.</returns>
	private static UserTextFinding? Judge(SyntaxNode node, string text, SyntaxNode expression, string path, string[] lines)
	{
		var line = node.GetLocation().GetLineSpan().StartLinePosition.Line;
		if (IsMarked(lines, line) || IsMarkedAroundStart(lines, expression) || IsInDiagnosticContext(node))
		{
			return null;
		}

		var rule = ChooseRule(text, expression);
		return rule is null ? null : new UserTextFinding(path, line + 1, text, rule);
	}

	/// <summary>
	/// Chooses the rule the text breaks, if any.
	/// </summary>
	/// <param name="text">The text value.</param>
	/// <param name="expression">The expression that holds the text.</param>
	/// <returns>The rule name, or <see langword="null"/> when no rule applies.</returns>
	private static string? ChooseRule(string text, SyntaxNode expression)
	{
		if (TextHeuristics.HasLetterAndIsNotTechnical(text) && IsGivenToTextMember(expression))
		{
			return "text-member";
		}

		return TextHeuristics.HasTwoWords(text) ? "two-words" : null;
	}

	/// <summary>
	/// Tells whether the line of the text carries the marker comment.
	/// </summary>
	/// <param name="lines">The lines of the file.</param>
	/// <param name="line">The 0-based line of the text.</param>
	/// <returns><see langword="true"/> when the text is marked as not a user text.</returns>
	private static bool IsMarked(string[] lines, int line)
	{
		return TextHeuristics.IsMarked(lines[line]);
	}

	/// <summary>
	/// Tells whether the marker sits on the first line of the expression, or on the line above a raw string literal, whose opening line cannot carry a comment.
	/// </summary>
	/// <param name="lines">The lines of the file.</param>
	/// <param name="expression">The literal or the interpolated string that holds the text.</param>
	/// <returns><see langword="true"/> when the text is marked as not a user text.</returns>
	private static bool IsMarkedAroundStart(string[] lines, SyntaxNode expression)
	{
		var start = expression.GetLocation().GetLineSpan().StartLinePosition.Line;
		var isRaw = expression.ToString().TrimStart('$', '@').StartsWith("\"\"\"", StringComparison.Ordinal);
		return IsMarked(lines, start) || (isRaw && start > 0 && IsMarked(lines, start - 1));
	}

	/// <summary>
	/// Tells whether the node sits in an attribute, a logging call, a throw or an <c>Error</c> definition, none of which reaches a user.
	/// </summary>
	/// <param name="node">The node to place.</param>
	/// <returns><see langword="true"/> when the text is a diagnostic.</returns>
	private static bool IsInDiagnosticContext(SyntaxNode node)
	{
		foreach (var ancestor in node.Ancestors())
		{
			var diagnostic = ancestor switch
			{
				AttributeSyntax => true,
				ThrowStatementSyntax => true,
				ThrowExpressionSyntax => true,
				InvocationExpressionSyntax invocation => IsLoggingCall(invocation),
				ObjectCreationExpressionSyntax creation => IsNamed(creation.Type, "Error"),
				ImplicitObjectCreationExpressionSyntax implicitCreation => IsErrorDeclaration(implicitCreation),
				_ => false,
			};

			if (diagnostic)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Tells whether an invocation is a call to a logger: a method whose name starts with <c>Log</c>.
	/// </summary>
	/// <param name="invocation">The invocation to read.</param>
	/// <returns><see langword="true"/> for a logging call.</returns>
	private static bool IsLoggingCall(InvocationExpressionSyntax invocation)
	{
		var name = invocation.Expression switch
		{
			MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
			IdentifierNameSyntax identifier => identifier.Identifier.Text,
			_ => string.Empty,
		};

		return name.StartsWith("Log", StringComparison.Ordinal);
	}

	/// <summary>
	/// Tells whether a target-typed <c>new(...)</c> initializes a variable of type <c>Error</c>.
	/// </summary>
	/// <param name="creation">The creation to read.</param>
	/// <returns><see langword="true"/> for an <c>Error</c> definition.</returns>
	private static bool IsErrorDeclaration(ImplicitObjectCreationExpressionSyntax creation)
	{
		return creation.Parent?.Parent?.Parent is VariableDeclarationSyntax declaration && IsNamed(declaration.Type, "Error");
	}

	/// <summary>
	/// Tells whether a type syntax is the simple or qualified name given.
	/// </summary>
	/// <param name="type">The type syntax.</param>
	/// <param name="name">The simple name to compare.</param>
	/// <returns><see langword="true"/> when the last name of the type is <paramref name="name"/>.</returns>
	private static bool IsNamed(TypeSyntax type, string name)
	{
		return string.Equals(type.ToString().Split('.')[^1], name, StringComparison.Ordinal);
	}

	/// <summary>
	/// Tells whether the expression is assigned to, or passed by name to, a member whose name ends like a text.
	/// </summary>
	/// <param name="expression">The literal, or the interpolated string that holds the text.</param>
	/// <returns><see langword="true"/> when the target member is named like a text.</returns>
	private static bool IsGivenToTextMember(SyntaxNode expression)
	{
		var current = expression;
		while (current.Parent is ParenthesizedExpressionSyntax or ConditionalExpressionSyntax or BinaryExpressionSyntax or InterpolationSyntax or CastExpressionSyntax)
		{
			current = current.Parent;
		}

		var name = current.Parent switch
		{
			AssignmentExpressionSyntax assignment when assignment.Right == current => LastName(assignment.Left),
			ArgumentSyntax { NameColon: { } nameColon } => nameColon.Name.Identifier.Text,
			EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator } => declarator.Identifier.Text,
			EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Identifier.Text,
			ArrowExpressionClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Identifier.Text,
			_ => null,
		};

		if (name is null)
		{
			return false;
		}

		var pascalName = char.ToUpperInvariant(name[0]) + name[1..];
		return TextMemberSuffixes.Any(suffix => pascalName.EndsWith(suffix, StringComparison.Ordinal));
	}

	/// <summary>
	/// Gets the last simple name of an assignment target, such as <c>Title</c> in <c>model.Title</c>.
	/// </summary>
	/// <param name="target">The left side of the assignment.</param>
	/// <returns>The member name, or <see langword="null"/> for any other target.</returns>
	private static string? LastName(ExpressionSyntax target)
	{
		return target switch
		{
			IdentifierNameSyntax identifier => identifier.Identifier.Text,
			MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
			_ => null,
		};
	}
	#endregion
}
