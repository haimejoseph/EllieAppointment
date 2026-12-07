namespace EllieAppointment.Domain;

/// <summary>English counts for messages shown to users.</summary>
internal static class Wording
{
    /// <summary>"1 upcoming appointment", "3 upcoming appointments".</summary>
    public static string Count(int count, string singular) => count == 1 ? $"1 {singular}" : $"{count} {singular}s";

    public static string ItOrThem(int count) => count == 1 ? "it" : "them";
}
