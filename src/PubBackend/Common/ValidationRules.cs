namespace PubBackend.Common;

public static class ValidationRules
{
    public const string Username = @"^[A-Za-z0-9_.]{3,20}$";
    public const string UsernameMessage = "Username must be 3-20 characters: letters, digits, _ and .";

    // any letters incl. č ć š đ ž, words joined by a space, - or '
    public const string PersonName = @"^[\p{L}\p{M}]+([ '\-][\p{L}\p{M}]+)*$";
    public const string PersonNameMessage = "Names may contain only letters, spaces, - and '.";
    public const int PersonNameMaxLength = 50;

    public const string Password = @"^(?=.*\p{Ll})(?=.*\p{Lu})(?=.*\d)(?=.*[^\p{L}\d]).{8,128}$";
    public const string PasswordMessage =
        "Password must be 8-128 characters with a lowercase and an uppercase letter, a digit and a symbol.";

    public const int EmailMaxLength = 254;
}
