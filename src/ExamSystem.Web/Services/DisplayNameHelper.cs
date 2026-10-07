using System.Text.RegularExpressions;

namespace ExamSystem.Web.Services;

// Turns a login email into something presentable, since teachers and students
// don't have a display name field yet — just email. "vivian23@gmail.com" becomes
// "Vivian". Good enough for a greeting and a nav chip; not a substitute for a real
// profile name field if one gets added later.
public static class DisplayNameHelper
{
    public static string FromEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return "there";
        }

        var local = email.Split('@')[0].Replace('.', ' ').Replace('_', ' ').Replace('-', ' ');
        var parts = local.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return "there";
        }

        // Trailing digits on the last word are usually just a username suffix (vivian23),
        // not part of the name itself.
        parts[^1] = Regex.Replace(parts[^1], @"\d+$", "");
        parts = parts.Where(p => p.Length > 0).ToArray();
        if (parts.Length == 0)
        {
            return "there";
        }

        return string.Join(" ", parts.Select(p => char.ToUpper(p[0]) + (p.Length > 1 ? p[1..] : "")));
    }
}