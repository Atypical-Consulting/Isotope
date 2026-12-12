namespace Isotope;

// Compiled into Isotope.Generator too (netstandard2.0), through a linked file.
internal static class Kebab
{
    /// <summary>
    /// <c>CheckCoverage</c> to <c>check-coverage</c>, acronyms kept together (<c>TestAOT</c> to
    /// <c>test-aot</c>, <c>HTTPServer</c> to <c>http-server</c>).
    /// </summary>
    public static string From(string name)
    {
        var kebab = new System.Text.StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            // A dash before an upper-case letter that follows a non-upper one (an underscore is already
            // a separator), or that starts a word after an acronym.
            if (i > 0 && char.IsUpper(name[i]) && name[i - 1] != '_' && name[i - 1] != '-'
                && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                kebab.Append('-');
            }

            kebab.Append(char.ToLowerInvariant(name[i]));
        }

        return kebab.ToString();
    }
}
