import type { ReactNode } from "react";
import "@/styles/home.css";

export function HomeHeroLayout({
  children,
  search,
  shortcuts,
}: {
  children: ReactNode;
  search: ReactNode;
  shortcuts?: ReactNode;
}) {
  return (
    <section className="home-hero">
      {children}
      <div className="home-search-area">{search}</div>
      <span className="home-hero-art" aria-hidden="true" />
      {shortcuts}
    </section>
  );
}

export function HomeDashboardLayout({
  children,
  aside,
}: {
  children: ReactNode;
  aside: ReactNode;
}) {
  return (
    <div className="home-dashboard">
      <div className="home-main">{children}</div>
      {aside}
    </div>
  );
}
