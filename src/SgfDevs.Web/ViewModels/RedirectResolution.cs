namespace SGFDevs.ViewModels;

public sealed record RedirectRequest(string Path, string Query);

public sealed record RedirectResponse(string Location, bool Permanent);
