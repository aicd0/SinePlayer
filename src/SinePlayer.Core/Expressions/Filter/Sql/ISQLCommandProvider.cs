// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Core.Database.SqlHelpers;

namespace SinePlayer.Core.Expressions.Filter.Sql;

public interface ISQLCommandProvider
{
    ICondition CreateVariableCondition(IReadOnlyList<string> path);

    ICondition CreateListCondition(List<VariableOrValue> path);

    ICondition CreateComparisonCondition(VariableOrValue left, VariableOrValue right, ComparisonTypeEnum comparisonType);

    ICondition CreateInCondition(List<VariableOrValue> left, List<VariableOrValue> right);
}