using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using CouponORama.Cli.Login;
using CouponORama.Core.Meijer;

namespace CouponORama.Cli.Commands;

/// <summary>The <c>login</c> command and the signed-in session that the Meijer commands share.</summary>
public static class SessionCommands
{
    private const string WindowsOnly =
        "The Meijer features need Windows (sign-in uses Microsoft Edge and Windows encryption).";

    /// <summary>Runs <c>login</c>. Returns the process exit code.</summary>
    public static async Task<int> LoginAsync(string sessionPath)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine(WindowsOnly);
            return 1;
        }

        var session = await EdgeLogin.RunAsync(EdgeLogin.DefaultTimeout);
        new MeijerSessionStore(sessionPath, new DpapiProtector()).Save(session);
        Console.WriteLine($"Signed in. Store #{session.StoreId}. Session saved; it lasts about a week.");
        return 0;
    }

    /// <summary>
    /// The saved session, for commands that call Meijer. If there isn't one (or this isn't Windows),
    /// prints why and exits the process with code 1.
    /// </summary>
    public static MeijerSession RequireSession(string sessionPath)
    {
        if (!OperatingSystem.IsWindows())
            return Exit(WindowsOnly);

        return new MeijerSessionStore(sessionPath, new DpapiProtector()).Load()
            ?? Exit("Not signed in. Run \"coupon-o-rama login\" first.");
    }

    [DoesNotReturn]
    private static MeijerSession Exit(string message)
    {
        Console.Error.WriteLine(message);
        Environment.Exit(1);
        throw new UnreachableException();
    }
}
