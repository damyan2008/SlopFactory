using Microsoft.Data.SqlClient;

namespace Meth.Tests
{
    internal static class SqlAssert
    {
        /// <summary>Asserts that the action fails with the given SQL Server error number (directly or inside an EF exception).</summary>
        public static async Task RejectedAsync(Func<Task> action, int errorNumber)
        {
            var exception = await Record.ExceptionAsync(action);
            var sql = exception as SqlException ?? exception?.InnerException as SqlException;
            Assert.True(sql is not null, $"Expected SQL error {errorNumber}, got {exception?.GetType().Name ?? "no exception"}: {exception?.Message}");
            Assert.Equal(errorNumber, sql.Number);
        }
    }
}
