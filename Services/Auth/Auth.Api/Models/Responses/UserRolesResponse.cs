namespace Auth.Api.Models.Responses;

public sealed record UserRolesResponse(
    string UserId,
    System.Collections.Generic.IList<string> Roles);