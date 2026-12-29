import { useFormatters } from "@alias/i18n";
import { cn } from "../cn";

export interface AmountProps {
  /** The decimal string of the API ("4862300.50"), as it is: never convert an amount to a number (TD-06). */
  readonly value: number | string;
  /** ISO 4217 code (default MAD). */
  readonly currency?: string;
  readonly className?: string;
}

/**
 * An amount in the suite's display format ("4.862.300 MAD", owner decision D-26), the same in every locale.
 * Isolated left-to-right (`<bdi dir="ltr">`), so digits, separators and the code keep their order inside
 * Arabic text; tabular digits line up in columns; never wraps.
 */
export function Amount({ value, currency, className }: AmountProps) {
  const format = useFormatters();
  return (
    <bdi dir="ltr" className={cn("tabular-nums whitespace-nowrap", className)}>
      {format.amount(value, currency)}
    </bdi>
  );
}
