import { isApiError, type ApiErrorKind } from "@alias/api-client";
import { useTranslation } from "@alias/i18n";
import {
  archShapeClassName,
  Button,
  cn,
  Field,
  IconButton,
  Input,
  LanguageSwitcher,
  Logo,
  OfflineBanner,
  ZelligeLattice,
  type FieldError,
} from "@alias/ui";
import { CircleAlert, Clock, Eye, EyeOff, LogIn } from "lucide-react";
import { useEffect, useId, useRef, useState, type SyntheticEvent } from "react";
import { problemMessageKey } from "../problems";
import { useSession } from "../session/session-context";

type LoginProblem = "invalidCredentials" | "tooManyAttempts" | "unreachable" | "unexpected";

function problemOf(kind: ApiErrorKind | undefined): LoginProblem {
  switch (kind) {
    case "invalid-credentials":
      return "invalidCredentials";
    case "rate-limited":
      return "tooManyAttempts";
    case "network":
      return "unreachable";
    default:
      return "unexpected";
  }
}

export interface LoginScreenProps {
  /** Why the user is here: the session ended while working, or the user signed out. */
  readonly reason?: "expired" | "signed-out" | undefined;
}

/**
 * Sign-in (ADR-0005 cookie session, T03 contract). Every failure — unknown user, wrong password, locked or
 * disabled account — gets one generic message (AT-M1-01, no enumeration); a 429 gets "too many attempts". Password managers and paste work
 * (`autocomplete`, WCAG 3.3.8). Médina: the ink panel with the zellige lattice is the one bold element.
 */
export function LoginScreen({ reason }: LoginScreenProps) {
  const { t } = useTranslation("crm");
  const { signIn } = useSession();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<LoginProblem | undefined>();
  // Translation key of the problem type's message (by slug), shown under an unexpected failure.
  const [detail, setDetail] = useState<string | undefined>();
  const [errors, setErrors] = useState<{ email?: FieldError; password?: FieldError }>({});
  const emailRef = useRef<HTMLInputElement>(null);
  const passwordRef = useRef<HTMLInputElement>(null);
  const titleId = useId();

  useEffect(() => {
    document.title = t("login.documentTitle");
  }, [t]);

  const submit = async (event: SyntheticEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (busy) return;
    const missing = {
      ...(email.trim() ? {} : { email: { key: "validation.required" } }),
      ...(password ? {} : { password: { key: "validation.required" } }),
    };
    setErrors(missing);
    setProblem(undefined);
    setDetail(undefined);
    if (missing.email) {
      emailRef.current?.focus();
      return;
    }
    if (missing.password) {
      passwordRef.current?.focus();
      return;
    }
    setBusy(true);
    try {
      await signIn(email.trim(), password);
    } catch (error) {
      const next = problemOf(isApiError(error) ? error.kind : undefined);
      setProblem(next);
      setDetail(next === "unexpected" && isApiError(error) ? problemMessageKey(error) : undefined);
      setPassword("");
      setBusy(false);
      passwordRef.current?.focus();
    }
  };

  return (
    <div className="flex min-h-dvh flex-col bg-canvas text-fg lg:flex-row">
      {/* Brand panel: ink band with the zellige lattice (decorative); the text is part of the page. */}
      <div
        data-surface="ink"
        className="relative flex shrink-0 flex-col overflow-hidden bg-surface px-6 pt-6 pb-8 text-fg lg:w-(--alias-auth-panel-width) lg:px-12 lg:py-12"
      >
        <ZelligeLattice className="absolute inset-0 h-full w-full" />
        <div className="relative flex flex-wrap items-center gap-2.5">
          <Logo />
          <span className="text-base font-medium text-fg-muted">{t("app.product")}</span>
        </div>
        <div className="relative mt-8 flex flex-col gap-4 lg:mt-auto">
          <span
            aria-hidden="true"
            className={cn(
              "hidden items-center justify-center border-2 border-accent bg-surface lg:flex [--alias-arch-w:var(--alias-auth-arch-width)]",
              archShapeClassName,
            )}
          >
            <span className="size-5 rotate-45 bg-accent" />
          </span>
          <p className="text-xl font-bold tracking-tight lg:text-2xl">{t("login.brandTitle")}</p>
          <p className="max-w-sm text-sm text-fg-muted">{t("login.brandText")}</p>
        </div>
      </div>

      <div className="flex min-w-0 flex-1 flex-col">
        <OfflineBanner />
        <div className="flex justify-end px-4 pt-3">
          <LanguageSwitcher />
        </div>
        <main className="flex flex-1 items-start justify-center px-4 pt-6 pb-12 lg:items-center lg:pt-0">
          <div className="w-full max-w-(--alias-auth-form-width)">
            <h1 id={titleId} className="text-2xl font-bold tracking-tight text-fg-strong">
              {t("login.title")}
            </h1>
            <p className="mt-1 text-sm text-fg-muted">{t("login.subtitle")}</p>

            {reason === "expired" && !problem ? (
              <p
                role="status"
                className="mt-5 flex items-start gap-2.5 rounded-control border border-info-border bg-info-bg px-3 py-2.5 text-sm text-info-fg"
              >
                <Clock aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
                {t("login.expired")}
              </p>
            ) : null}
            <div role="alert" className="empty:hidden">
              {problem ? (
                <div className="mt-5 flex items-start gap-2.5 rounded-control border border-danger-border bg-danger-bg px-3 py-2.5 text-sm text-danger-fg">
                  <CircleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
                  <div className="flex flex-col gap-1">
                    <p className="font-medium">{t(`login.errors.${problem}`)}</p>
                    {detail ? <p>{t(detail)}</p> : null}
                  </div>
                </div>
              ) : null}
            </div>

            <form
              noValidate
              aria-labelledby={titleId}
              onSubmit={(event) => {
                void submit(event);
              }}
              className="mt-6 flex flex-col gap-4"
            >
              <Field label={t("login.email")} error={errors.email} required>
                {(control) => (
                  <Input
                    {...control}
                    ref={emailRef}
                    type="email"
                    name="email"
                    autoComplete="username"
                    inputMode="email"
                    spellCheck={false}
                    dir="ltr"
                    value={email}
                    onChange={(event) => {
                      setEmail(event.target.value);
                    }}
                  />
                )}
              </Field>
              <Field label={t("login.password")} error={errors.password} required>
                {(control) => (
                  <div className="relative">
                    <Input
                      {...control}
                      ref={passwordRef}
                      type={showPassword ? "text" : "password"}
                      name="password"
                      autoComplete="current-password"
                      spellCheck={false}
                      dir="ltr"
                      value={password}
                      onChange={(event) => {
                        setPassword(event.target.value);
                      }}
                      className="pe-11"
                    />
                    <IconButton
                      label={t(showPassword ? "login.hidePassword" : "login.showPassword")}
                      aria-pressed={showPassword}
                      icon={showPassword ? <EyeOff /> : <Eye />}
                      size="sm"
                      className="absolute inset-y-0 end-1 my-auto"
                      onClick={() => {
                        setShowPassword((shown) => !shown);
                      }}
                    />
                  </div>
                )}
              </Field>
              <Button
                type="submit"
                size="lg"
                className="mt-2 w-full"
                loading={busy}
                loadingLabel={t("login.signingIn")}
                icon={<LogIn aria-hidden="true" className="rtl:-scale-x-100" />}
              >
                {t("login.submit")}
              </Button>
            </form>
          </div>
        </main>
      </div>
    </div>
  );
}
