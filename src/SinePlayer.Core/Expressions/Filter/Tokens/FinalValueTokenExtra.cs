// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Text;

namespace SinePlayer.Core.Expressions.Filter.Tokens;

public class FinalValueTokenExtra(FinalValueTokenExtra.TypeEnum type, string value) : ITokenExtra
{
    public readonly TypeEnum Type = type;
    public readonly string Value = value;

    public void ToString(StringBuilder stringBuilder)
    {
        stringBuilder.Append(Value);
    }

    public enum TypeEnum
    {
        True,
        False,
        StringLiteral,
        NumberLiteralInteger,
        NumberLiteralDecimal,
    }
}