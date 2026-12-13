import type { ReactNode } from "react";
import "@/styles/home.css";

export function HomeHeroLayout({
  children,
  search,
}: {
  children: ReactNode;
  search: ReactNode;
}) {
  return (
    <section className="home-hero">
      {children}
      {search}
      <span className="home-hero-art" aria-hidden="true" />
    </section>
  );
}

export function HomeDashboardLayout({
  children,
  guide,
}: {
  children: ReactNode;
  guide: ReactNode;
}) {
  return (
    <div className="home-dashboard">
      <div className="home-main">{children}</div>
      {guide}
    </div>
  );
}

export function HomeGuideLayout({
  title,
  children,
}: {
  title: ReactNode;
  children: ReactNode;
}) {
  return (
    <aside className="home-about" aria-labelledby="home-about-title">
      <div className="home-section-title">
        <h2 id="home-about-title">{title}</h2>
      </div>
      <div className="home-guide-content">{children}</div>
    </aside>
  );
}
