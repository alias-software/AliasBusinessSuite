import type { FetchLike } from "@alias/api-client";
import { I18nProvider, useTranslation, type I18nInstance } from "@alias/i18n";
import {
  Button,
  DensityProvider,
  EmptyState,
  ErrorState,
  LoadingState,
  Logo,
  OfflineBanner,
  PageScrollLock,
  PermissionDenied,
  ToastProvider,
} from "@alias/ui";
import { Compass } from "lucide-react";
import { useEffect, type ReactNode } from "react";
import { AccountsPage } from "./accounts/AccountsPage";
import { AppErrorBoundary } from "./AppErrorBoundary";
import { LoginScreen } from "./auth/LoginScreen";
import { Link, RouterProvider } from "./Router";
import { paths, useRouter } from "./routes";
import { useSession } from "./session/session-context";
import { SessionProvider } from "./session/SessionProvider";
import { CrmShell } from "./shell/CrmShell";

/** Before the session is known (or when the server cannot be reached): brand and one message. */
function StartupFrame({ children }: { readonly children: ReactNode }) {
  return (
    <div className="flex min-h-dvh flex-col bg-canvas text-fg">
      <div data-surface="ink" className="bg-surface px-4 py-4 text-fg">
        <Logo />
      </div>
      <OfflineBanner />
      <main className="flex flex-1 items-start justify-center px-4 pt-16">
        <div className="w-full max-w-md">{children}</div>
      </main>
    </div>
  );
}

/** Unknown path (QA round 4 L2: an h1, like the crash screen). */
function NotFound() {
  const { t } = useTranslation("crm");
  useEffect(() => {
    document.title = t("notFound.documentTitle");
  }, [t]);
  return (
    <EmptyState
      headingLevel={1}
      icon={Compass}
      title={t("notFound.title")}
      description={t("notFound.text")}
      action={
        <Button asChild variant="secondary">
          <Link to={paths.accounts}>{t("notFound.back")}</Link>
        </Button>
      }
    />
  );
}

/** Signed in, but no company membership (QA round 4 L2: the page has an h1 and its own title). */
function NoCompany() {
  const { t } = useTranslation("crm");
  useEffect(() => {
    document.title = t("company.noneDocumentTitle");
  }, [t]);
  return (
    <PermissionDenied
      headingLevel={1}
      title={t("company.noneTitle")}
      description={t("company.noneText")}
    />
  );
}

function Page() {
  const { route } = useRouter();
  return route.name === "not-found" ? <NotFound /> : <AccountsPage />;
}

function Root() {
  const { t } = useTranslation("crm");
  const { state, retry, activeCompany } = useSession();
  const { route, navigate } = useRouter();

  useEffect(() => {
    if (route.name === "home") navigate(paths.accounts, { replace: true });
  }, [route.name, navigate]);

  switch (state.status) {
    case "checking":
      return (
        <StartupFrame>
          <LoadingState label={t("session.checking")} />
        </StartupFrame>
      );
    case "unreachable":
      return (
        <StartupFrame>
          <ErrorState
            title={t("session.unreachableTitle")}
            description={t(
              state.error.kind === "network" ? "errors.network" : "session.unreachableText",
            )}
            onRetry={retry}
            {...(state.error.traceId ? { reference: state.error.traceId } : {})}
          />
        </StartupFrame>
      );
    case "signed-out":
      return <LoginScreen reason={state.reason} />;
    case "signed-in":
      return (
        <CrmShell>
          {activeCompany ? (
            // Remounted per company: nothing loaded for one company is ever shown under another.
            <Page key={activeCompany.companyId} />
          ) : (
            <NoCompany />
          )}
        </CrmShell>
      );
  }
}

/** Display density remembered per signed-in user (opaque user id, review SR-1). */
function SessionDensity({ children }: { readonly children: ReactNode }) {
  const { state } = useSession();
  return (
    <DensityProvider userId={state.status === "signed-in" ? state.me.user.id : undefined}>
      {children}
    </DensityProvider>
  );
}

export interface AppProps {
  readonly i18n: I18nInstance;
  /** API transport; default the browser's `fetch` (tests and the dev mock pass the fake API). */
  readonly fetch?: FetchLike;
}

/**
 * CRM application root: translations (French by default, `<html lang dir>` kept in sync), the cookie
 * session and active company, the display density, notifications and the routes.
 */
export function App({ i18n, fetch }: AppProps) {
  return (
    <I18nProvider i18n={i18n}>
      <PageScrollLock />
      <AppErrorBoundary>
        <SessionProvider fetch={fetch}>
          <SessionDensity>
            <ToastProvider>
              <RouterProvider>
                <Root />
              </RouterProvider>
            </ToastProvider>
          </SessionDensity>
        </SessionProvider>
      </AppErrorBoundary>
    </I18nProvider>
  );
}
