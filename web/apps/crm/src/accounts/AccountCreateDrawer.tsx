import {
  accountFields,
  createIdempotentAttempt,
  emptyAccountDraft,
  isApiError,
  problemTypes,
  serverMessageKeys,
  toCreateAccountRequest,
  validateAccountDraft,
  type Account,
  type AccountDraft,
  type AccountField,
  type ApiError,
  type ApiErrorKind,
  type ProblemFieldError,
} from "@alias/api-client";
import { useTranslation } from "@alias/i18n";
import {
  Button,
  Drawer,
  DrawerClose,
  DrawerContent,
  Field,
  Input,
  Select,
  type FieldError,
} from "@alias/ui";
import { CircleAlert, Plus } from "lucide-react";
import { useEffect, useId, useRef, useState, type SyntheticEvent } from "react";
import { toFieldError } from "../messages";
import { problemMessageKey } from "../problems";
import { useSession } from "../session/session-context";
import { useCountryOptions } from "./country";
import { inputDirection } from "./direction";

type FormProblem = "network" | "inFlight" | "keyReused" | "forbidden" | "unexpected";
/** Failures that do not tell whether the server wrote the account. */
const unclearOutcomes: ReadonlySet<ApiErrorKind> = new Set<ApiErrorKind>([
  "network",
  "in-flight",
  "server",
  "invalid-response",
]);
type FieldErrors = Partial<Record<AccountField, FieldError>>;

function fieldErrorsFrom(errors: readonly ProblemFieldError[]): FieldErrors {
  const result: FieldErrors = {};
  for (const error of errors) {
    const field = accountFields.find((candidate) => candidate === error.field);
    // First error per field (the rules are checked in the same order on both sides).
    if (field && !result[field]) result[field] = toFieldError(error);
  }
  return result;
}

function unexpected(error: ApiError): { kind: FormProblem; detail?: string; reference?: string } {
  const detail = problemMessageKey(error);
  return {
    kind: "unexpected",
    ...(detail ? { detail } : {}),
    ...(error.traceId ? { reference: error.traceId } : {}),
  };
}

export interface AccountCreateDrawerProps {
  readonly onClose: () => void;
  /**
   * The account was created. `closed`: this sheet was closed while the request was in flight (the user may be
   * elsewhere now, or in a new create sheet with a new draft), so the page must not navigate (review N3).
   */
  readonly onCreated: (account: Account, outcome: { readonly closed: boolean }) => void;
}

/**
 * "New account" side sheet (M1 §3 fields and rules). Mounted for one visit of the create route, which is
 * one create attempt: validates on submit, then the server validates again — server field errors (path +
 * message key) land on the same fields, 409 duplicate code on the code field. The attempt keeps its
 * `Idempotency-Key` while the same values are sent again after a failure (ADR-0008).
 */
export function AccountCreateDrawer({ onClose, onCreated }: AccountCreateDrawerProps) {
  const { t } = useTranslation("crm");
  const { api } = useSession();
  const countries = useCountryOptions();
  const formId = useId();
  const [draft, setDraft] = useState<AccountDraft>(emptyAccountDraft);
  const [errors, setErrors] = useState<FieldErrors>({});
  // `detail`: translation key of the problem type's message (mapped by slug), shown under the generic text.
  const [problem, setProblem] = useState<{
    kind: FormProblem;
    detail?: string;
    reference?: string;
  }>();
  const [busy, setBusy] = useState(false);
  const [attempt] = useState(() => createIdempotentAttempt());
  // The key of a request without a clear answer (no response, 5xx, still running): the account may exist.
  const unconfirmedKey = useRef<string | undefined>(undefined);
  const controls = useRef<Partial<Record<AccountField, HTMLInputElement | HTMLSelectElement>>>({});
  // The sheet opens on the first field (the form is its purpose), through the drawer's initial focus and not
  // `autoFocus`, so the drawer records the opener and returns focus to it on close (review F-R2-1).
  const nameField = useRef<HTMLInputElement | HTMLSelectElement | null>(null);
  // This sheet instance is still open (mounted): a create that completes after it closed belongs to no sheet.
  const open = useRef(true);
  useEffect(() => {
    open.current = true;
    return () => {
      open.current = false;
    };
  }, []);

  const focusFirstInvalid = (invalid: FieldErrors) => {
    const first = accountFields.find((field) => invalid[field]);
    if (first) controls.current[first]?.focus();
  };

  const showFieldErrors = (invalid: FieldErrors) => {
    setErrors(invalid);
    focusFirstInvalid(invalid);
  };

  const submit = async (event: SyntheticEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (busy) return;
    setProblem(undefined);
    const clientErrors = fieldErrorsFrom(validateAccountDraft(draft));
    if (Object.keys(clientErrors).length > 0) {
      showFieldErrors(clientErrors);
      return;
    }
    setErrors({});
    const body = toCreateAccountRequest(draft);
    const idempotencyKey = attempt.keyFor(body);
    setBusy(true);
    try {
      const account = await api.createAccount(body, { idempotencyKey });
      attempt.settle();
      onCreated(account, { closed: !open.current });
    } catch (error) {
      setBusy(false);
      if (!isApiError(error) || unclearOutcomes.has(error.kind)) {
        unconfirmedKey.current = idempotencyKey;
      }
      if (!isApiError(error)) {
        setProblem({ kind: "unexpected" });
        return;
      }
      switch (error.kind) {
        case "validation":
        case "conflict": {
          // The server refused the key before it read the account: nothing was written, and the next try sends a
          // new key. Not when an earlier request with this key may have been accepted: a new key could then create
          // the account twice, so the user checks the list first.
          if (error.fieldErrors.some((e) => e.messageKey === serverMessageKeys.idempotencyKey)) {
            if (unconfirmedKey.current === idempotencyKey) {
              setProblem({ kind: "keyReused" });
              break;
            }
            attempt.settle();
          }
          const fromServer = fieldErrorsFrom(error.fieldErrors);
          // A duplicate code may come as a field error or only as the problem type (review M2; the client
          // maps problems by slug, never by the server's top-level messageKey): both land on the code field.
          if (
            error.kind === "conflict" &&
            !fromServer.code &&
            error.problemType === problemTypes.duplicateCode
          ) {
            fromServer.code = toFieldError({
              field: "code",
              messageKey: serverMessageKeys.duplicateCode,
            });
          }
          if (Object.keys(fromServer).length > 0) showFieldErrors(fromServer);
          else setProblem(unexpected(error));
          break;
        }
        case "network":
          setProblem({ kind: "network" });
          break;
        case "in-flight":
          setProblem({ kind: "inFlight" });
          break;
        case "idempotency-key-reused":
          attempt.settle();
          setProblem({ kind: "keyReused" });
          break;
        case "forbidden":
          setProblem({ kind: "forbidden" });
          break;
        case "unauthenticated":
          // The session-expired flow takes over (sign-in screen).
          break;
        default:
          setProblem(unexpected(error));
      }
    }
  };

  const errorCount = Object.keys(errors).length;
  const bind = (field: AccountField) => ({
    ref: (element: HTMLInputElement | HTMLSelectElement | null) => {
      if (element) controls.current[field] = element;
      else Reflect.deleteProperty(controls.current, field);
      if (field === "name") nameField.current = element;
    },
    name: field,
    value: draft[field],
    onChange: (event: { readonly target: { readonly value: string } }) => {
      const { value } = event.target;
      setDraft((current) => ({ ...current, [field]: value }));
      // An edited field loses its error; the others keep theirs until the next submit.
      if (errors[field]) {
        setErrors((current) => {
          const next = { ...current };
          Reflect.deleteProperty(next, field);
          return next;
        });
      }
    },
  });

  return (
    <Drawer
      open
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
    >
      <DrawerContent
        title={t("accounts.create.title")}
        description={t("accounts.create.description")}
        initialFocusRef={nameField}
        footer={
          <>
            <DrawerClose asChild>
              <Button variant="secondary">{t("accounts.create.cancel")}</Button>
            </DrawerClose>
            <Button
              type="submit"
              form={formId}
              loading={busy}
              loadingLabel={t("accounts.create.submitting")}
              icon={<Plus aria-hidden="true" />}
            >
              {t("accounts.create.submit")}
            </Button>
          </>
        }
      >
        <form
          id={formId}
          noValidate
          aria-label={t("accounts.create.title")}
          onSubmit={(event) => {
            void submit(event);
          }}
          className="flex flex-col gap-4"
        >
          {/* Persistent alert region: the summary or the request problem replaces its content. */}
          <div role="alert" className="empty:hidden">
            {errorCount > 0 ? (
              <p className="flex items-start gap-2.5 rounded-control border border-danger-border bg-danger-bg px-3 py-2.5 text-sm font-medium text-danger-fg">
                <CircleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
                {t("accounts.create.summary", { count: errorCount })}
              </p>
            ) : problem ? (
              <div className="flex items-start gap-2.5 rounded-control border border-danger-border bg-danger-bg px-3 py-2.5 text-sm text-danger-fg">
                <CircleAlert aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
                <div className="flex flex-col gap-1">
                  <p className="font-medium">{t(`accounts.create.errors.${problem.kind}`)}</p>
                  {problem.detail ? <p>{t(problem.detail)}</p> : null}
                  {problem.reference ? (
                    <p className="text-xs">
                      {t("accounts.create.reference", { reference: problem.reference })}
                    </p>
                  ) : null}
                </div>
              </div>
            ) : null}
          </div>

          <Field label={t("accounts.fields.name")} error={errors.name} required>
            {(control) => (
              <Input
                {...control}
                {...bind("name")}
                {...inputDirection(draft.name)}
                autoComplete="organization"
              />
            )}
          </Field>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field
              label={t("accounts.fields.code")}
              hint={t("accounts.fields.codeHint")}
              error={errors.code}
            >
              {(control) => (
                <Input
                  {...control}
                  {...bind("code")}
                  autoComplete="off"
                  spellCheck={false}
                  dir="ltr"
                />
              )}
            </Field>
            <Field
              label={t("accounts.fields.ice")}
              hint={t("accounts.fields.iceHint")}
              error={errors.ice}
            >
              {(control) => (
                <Input
                  {...control}
                  {...bind("ice")}
                  inputMode="numeric"
                  autoComplete="off"
                  spellCheck={false}
                  dir="ltr"
                  className="tabular-nums"
                />
              )}
            </Field>
          </div>
          <Field label={t("accounts.fields.email")} error={errors.email}>
            {(control) => (
              <Input
                {...control}
                {...bind("email")}
                type="email"
                inputMode="email"
                autoComplete="email"
                spellCheck={false}
                dir="ltr"
              />
            )}
          </Field>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label={t("accounts.fields.phone")} error={errors.phone}>
              {(control) => (
                <Input {...control} {...bind("phone")} type="tel" autoComplete="tel" dir="ltr" />
              )}
            </Field>
            <Field label={t("accounts.fields.city")} error={errors.city}>
              {(control) => (
                <Input
                  {...control}
                  {...bind("city")}
                  {...inputDirection(draft.city)}
                  autoComplete="address-level2"
                />
              )}
            </Field>
          </div>
          <Field label={t("accounts.fields.country")} error={errors.countryCode} required>
            {(control) => (
              <Select
                {...control}
                {...bind("countryCode")}
                options={countries}
                placeholder={false}
                autoComplete="country"
              />
            )}
          </Field>
        </form>
      </DrawerContent>
    </Drawer>
  );
}
