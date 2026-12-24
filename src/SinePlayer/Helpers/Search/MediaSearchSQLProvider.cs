// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using SinePlayer.Core.Database.SqlHelpers;
using SinePlayer.Core.Expressions.Common;
using SinePlayer.Core.Expressions.Search.Sql;
using SinePlayer.Data.Tables;

namespace SinePlayer.Helpers.Search;

internal class MediaSearchSQLProvider(Core.Expressions.Filter.Sql.ISQLCommandProvider expProvider) : ISQLCommandProvider
{
    private readonly Core.Expressions.Filter.Sql.ISQLCommandProvider _expProvider = expProvider;

    public bool IsHiddenFilter(string key)
    {
        return key == MediaSQLProviderUtils.VAR_HIDDEN;
    }

    public ICondition CreateNotHiddenCondition()
    {
        return new ComparisonCondition(ColumnOrValue.FromColumn(MediaTable.ColumnHidden), ColumnOrValue.FromValue(false));
    }

    public ICondition CreateFilterCondition(string key, string value)
    {
        switch (key)
        {
            case MediaSQLProviderUtils.VAR_EXP:
                {
                    Core.Expressions.Filter.ExpressionToken token;
                    try
                    {
                        token = ExpressionParser.ParseFilter(value);
                    }
                    catch (ExpressionException)
                    {
                        return new BooleanCondition(false);
                    }

                    ICondition condition;
                    try
                    {
                        condition = Core.Expressions.Filter.Sql.SQLGenerator.CreateQuery(token, _expProvider);
                    }
                    catch (ExpressionException)
                    {
                        return new BooleanCondition(false);
                    }

                    return condition;
                }

            case MediaSQLProviderUtils.VAR_TAG:
                return MediaSQLProviderUtils.CreateTagCondition(new ComparisonCondition(ColumnOrValue.FromColumn(MediaTagTable.ColumnContent), ColumnOrValue.FromValue(value)));

            case MediaSQLProviderUtils.VAR_HIDDEN:
                return value switch
                {
                    "0" => new ComparisonCondition(ColumnOrValue.FromColumn(MediaTable.ColumnHidden), ColumnOrValue.FromValue(false)),
                    "1" => new ComparisonCondition(ColumnOrValue.FromColumn(MediaTable.ColumnHidden), ColumnOrValue.FromValue(true)),
                    _ => new BooleanCondition(false),
                };

            default:
                return MediaSQLProviderUtils.CreateTagInTagCategoryCondition(key, new ComparisonCondition(ColumnOrValue.FromColumn(MediaTagTable.ColumnContent), ColumnOrValue.FromValue(value)));
        }
    }
}
