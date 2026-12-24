// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Text;

namespace SinePlayer.Core.Expressions.Search.Tokens;

public interface ITokenExtra
{
    void ToString(StringBuilder stringBuilder);
}