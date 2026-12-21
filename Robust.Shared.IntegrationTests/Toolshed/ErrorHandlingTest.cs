using System.Threading.Tasks;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Toolshed.Errors;

namespace Robust.UnitTesting.Shared.Toolshed;

[TestFixture]
internal sealed class ErrorHandlingTest : ToolshedTest
{
    [Test]
    public async Task ExceptionsAreErrors()
    {
        await Server.WaitAssertion(() =>
        {
            ExpectError<UnhandledExceptionError>();
            InvokeCommand("fuck", out _);
        });
    }

    [Test]
    public async Task DeepNestingIsAnError()
    {
        // Used to overflow the stack and kill the server process.
        var cmd = string.Concat(System.Linq.Enumerable.Repeat("explain ", 5000)) + "i 1";
        await Server.WaitAssertion(() => ParseError<Robust.Shared.Toolshed.Syntax.NestingTooDeepError>(cmd));
    }

    [Test]
    public async Task NoDivideByZeroError()
    {
        // This shouldn't throw, because toolshed is nice :)
        await Server.WaitAssertion(() =>
        {
            InvokeCommand<float>("f 1 / 0");
            InvokeCommand<int>("i 1 / 0");
        });
    }

    [Test]
    public async Task SelfNotForServerConsole()
    {
        await Server.WaitAssertion(() =>
        {
            ExpectError<NotForServerConsoleError>();
            InvokeCommand("self", out _);
        });
    }
}
