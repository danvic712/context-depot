import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { ArrowUpIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import "@/styles/back-to-top.css";

const paginationGap = 12;

/** Raises the fixed control only when its resting area would overlap pagination. */
function clearPagination(button: HTMLButtonElement, main: HTMLElement) {
  const { left, right } = button.getBoundingClientRect();
  const bottom =
    window.innerHeight - (parseFloat(getComputedStyle(button).bottom) || 0);
  const top = bottom - button.offsetHeight;
  let lift = 0;
  for (const bar of main.querySelectorAll(".pagination-bar")) {
    const bounds = bar.getBoundingClientRect();
    if (
      bounds.height > 0 &&
      bounds.right > left &&
      bounds.left < right &&
      bounds.bottom > top - paginationGap &&
      bounds.top < bottom + paginationGap
    ) {
      lift = Math.max(lift, bottom + paginationGap - bounds.top);
    }
  }
  button.dataset.docked = String(lift === 0);
  button.style.setProperty("--back-to-top-lift", `${-Math.ceil(lift)}px`);
}

/** Renders the shared fixed action when there is enough document scroll to return. */
export function BackToTop() {
  const { t } = useTranslation();
  const [visible, setVisible] = useState(false);
  const button = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    const main = document.getElementById("main-content");
    let frame = 0;
    const schedule = () => {
      if (frame) return;
      frame = requestAnimationFrame(() => {
        frame = 0;
        const shouldShow = window.scrollY > 400;
        if (shouldShow && button.current && main)
          clearPagination(button.current, main);
        setVisible(shouldShow);
      });
    };
    const observer =
      typeof ResizeObserver === "undefined"
        ? undefined
        : new ResizeObserver(schedule);
    if (main) observer?.observe(main);
    schedule();
    window.addEventListener("scroll", schedule, { passive: true });
    window.addEventListener("resize", schedule);
    return () => {
      cancelAnimationFrame(frame);
      observer?.disconnect();
      window.removeEventListener("scroll", schedule);
      window.removeEventListener("resize", schedule);
    };
  }, []);

  return (
    <Button
      ref={button}
      type="button"
      className="back-to-top"
      variant="secondary"
      data-visible={visible}
      aria-hidden={!visible || undefined}
      tabIndex={visible ? undefined : -1}
      aria-label={t("backToTop")}
      title={t("backToTop")}
      onClick={() => {
        document.getElementById("main-content")?.focus({ preventScroll: true });
        window.scrollTo({
          top: 0,
          behavior: window.matchMedia("(prefers-reduced-motion: reduce)")
            .matches
            ? "instant"
            : "smooth",
        });
      }}
    >
      <ArrowUpIcon aria-hidden="true" />
      <span className="back-to-top-label" aria-hidden="true">
        {t("backToTop")}
      </span>
    </Button>
  );
}
