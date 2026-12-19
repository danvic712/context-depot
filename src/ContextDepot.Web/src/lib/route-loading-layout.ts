/** Uses the destination's outer page layout for initial and in-app loading states. */
export function routeLoadingLayout(pathname: string): string {
  if (/^\/reviews(?:\/(?:issues|context)\/[^/]+)?\/?$/.test(pathname))
    return "reviews";
  switch (pathname) {
    case "/":
      return "home";
    case "/search":
      return "search";
    case "/spaces":
      return "spaces";
    case "/settings":
      return "settings";
    case "/activity":
      return "activity";
    default:
      return pathname.startsWith("/spaces/") ? "space" : "loading";
  }
}
