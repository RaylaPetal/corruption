namespace Corruption.Core;

/// Contact in words, as the local player reads it.
public static class ContactText
{
    /// Like "You're in Bob's ass" or "Bob is in your mouth".
    public static string Describe(Contact contact, string? partner)
    {
        var name = string.IsNullOrEmpty(partner) ? null : partner.Split(' ')[0];
        return contact.Entering ? $"You're in {(name is null ? "their" : name + "'s")} {contact.Opening}" : $"{name ?? "Your partner"} is in your {contact.Opening}";
    }
}
