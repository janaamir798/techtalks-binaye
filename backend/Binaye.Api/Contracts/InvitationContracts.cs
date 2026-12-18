namespace Binaye.Api.Contracts;

/// <summary>
/// A new invitation. <c>Link</c> is what the treasurer copies and sends to the resident
/// (e.g. on WhatsApp; sending emails is out of scope). The token inside it is shown only once.
/// </summary>
public record InvitationDto(Guid InvitationId, Guid ApartmentId, string ApartmentNumber, string Link, DateTime ExpiresAt);
