namespace ParkingTracker.AdminWeb.Features.Authentication.Tokens;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The two API tokens of one admin session: the access token of the API (about 15 minutes) and the single-use refresh
///              token that renews it. They live only in the server-side store, never in the cookie or the page.
/// </summary>
/// <param name="AccessToken">The bearer token for the admin API.</param>
/// <param name="AccessTokenExpiresAt">When the access token expires.</param>
/// <param name="RefreshToken">The single-use token that gets the next pair.</param>
public sealed record AdminTokens(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken);
