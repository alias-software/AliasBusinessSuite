import { useTranslation } from "@alias/i18n";
import { Button, ErrorState, Logo } from "@alias/ui";
import { RotateCw } from "lucide-react";
import { Component, useEffect, type ErrorInfo, type ReactNode } from "react";

interface AppErrorBoundaryProps {
  readonly children: ReactNode;
  /** Reloads the page (tests pass a spy). */
  readonly onReload?: () => void;
}

interface AppErrorBoundaryState {
  readonly failed: boolean;
}

function CrashScreen({ onReload }: { readonly onReload: () => void }) {
  const { t } = useTranslation("crm");
  useEffect(() => {
    document.title = t("crash.documentTitle");
  }, [t]);
  return (
    <div className="flex min-h-dvh flex-col bg-canvas text-fg">
      <div data-surface="ink" className="bg-surface px-4 py-4 text-fg">
        <Logo />
      </div>
      <main className="flex flex-1 items-start justify-center px-4 pt-16">
        <div className="flex w-full max-w-md flex-col items-center gap-4">
          {/* The crash screen is the whole page: its title is the page heading (review N1). */}
          <ErrorState title={t("crash.title")} description={t("crash.text")} headingLevel={1} />
          <Button onClick={onReload} icon={<RotateCw />}>
            {t("crash.reload")}
          </Button>
        </div>
      </main>
    </div>
  );
}

/**
 * Last-resort boundary (review M1/S7): an unexpected rendering error shows a localized message and a reload
 * action instead of a blank page. No error detail is shown (it may contain data); it goes to the console.
 */
export class AppErrorBoundary extends Component<AppErrorBoundaryProps, AppErrorBoundaryState> {
  override state: AppErrorBoundaryState = { failed: false };

  static getDerivedStateFromError(): AppErrorBoundaryState {
    return { failed: true };
  }

  override componentDidCatch(error: unknown, info: ErrorInfo) {
    console.error("ALIAS CRM: unexpected error", error, info.componentStack);
  }

  override render() {
    if (!this.state.failed) return this.props.children;
    return (
      <CrashScreen
        onReload={
          this.props.onReload ??
          (() => {
            window.location.reload();
          })
        }
      />
    );
  }
}
