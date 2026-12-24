// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Text;

using SinePlayer.Core.Expressions.Common;

namespace SinePlayer.Core.Expressions.Filter.Tokens;

public class FinalListTokenExtra : ITokenExtra
{
    public readonly IReadOnlyList<ExpressionToken> Expressions;

    public FinalListTokenExtra(IEnumerable<ExpressionToken> expressions)
    {
        foreach (ExpressionToken expression in expressions)
        {
            if (expression.Level != ExpressionToken.LEVEL_FINAL)
            {
                throw new ExpressionException("All parameters must be final tokens.");
            }
        }

        Expressions = (List<ExpressionToken>)[.. expressions];
    }

    public void ToString(StringBuilder stringBuilder)
    {
        stringBuilder.Append('(');
        for (int i = 0; i < Expressions.Count; i++)
        {
            if (i > 0)
            {
                stringBuilder.Append(", ");
            }
            Expressions[i].Extra?.ToString(stringBuilder);
        }
        stringBuilder.Append(')');
    }
}