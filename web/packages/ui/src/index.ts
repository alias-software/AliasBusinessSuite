// @alias/ui — ALIAS design system: tokens (styles.css), brand slot and accessible components (T07a).
export { brandName, Logo, type LogoProps } from "../brand/Logo";
export { cn } from "./cn";
export { uiNamespace, uiResources } from "./i18n";
export { VisuallyHidden, type VisuallyHiddenProps } from "./VisuallyHidden";

export { Amount, type AmountProps } from "./components/Amount";
export { AnnouncerProvider, type AnnouncerProviderProps } from "./components/Announcer";
export { useAnnounce, type Announce } from "./components/announcer-context";
export { AppShell, type AppShellProps, type NavigationItem } from "./components/AppShell";
export { archShapeClassName } from "./components/arch";
export { Badge, type BadgeProps, type BadgeTone } from "./components/Badge";
export { Button, type ButtonProps } from "./components/Button";
export { buttonClassName, type ButtonSize, type ButtonVariant } from "./components/button-styles";
export { Checkbox, type CheckboxProps } from "./components/Checkbox";
export {
  CompanySwitcher,
  type CompanyOption,
  type CompanySwitcherProps,
} from "./components/CompanySwitcher";
export { DataTable, type DataTableColumn, type DataTableProps } from "./components/DataTable";
export {
  defaultDensity,
  densities,
  densityStorageKey,
  useDensity,
  type Density,
  type DensityContextValue,
} from "./components/density-context";
export { DensityProvider, type DensityProviderProps } from "./components/DensityProvider";
export {
  Dialog,
  DialogClose,
  DialogContent,
  DialogTrigger,
  type DialogContentProps,
} from "./components/Dialog";
export {
  Drawer,
  DrawerClose,
  DrawerContent,
  DrawerTrigger,
  type DrawerContentProps,
  type DrawerSide,
} from "./components/Drawer";
export { EmptyState, type EmptyStateProps } from "./components/EmptyState";
export { ErrorState, type ErrorStateProps } from "./components/ErrorState";
export {
  Field,
  type FieldControlProps,
  type FieldError,
  type FieldProps,
} from "./components/Field";
export { IconButton, type IconButtonProps } from "./components/IconButton";
export { Input, type InputProps } from "./components/Input";
export { LanguageSwitcher, type LanguageSwitcherProps } from "./components/LanguageSwitcher";
export { initialsOf } from "./components/initials";
export { focusMainContent, mainContentId } from "./components/main-content";
export { Monogram, type MonogramProps, type MonogramSize } from "./components/Monogram";
export { OfflineBanner, type OfflineBannerProps } from "./components/OfflineBanner";
export { useOnlineStatus } from "./components/useOnlineStatus";
export { PageHeader, type PageHeaderProps } from "./components/PageHeader";
export { PageScrollLock } from "./components/PageScrollLock";
export { Pagination, type PaginationProps } from "./components/Pagination";
export { PermissionDenied, type PermissionDeniedProps } from "./components/PermissionDenied";
export { Select, type SelectOption, type SelectProps } from "./components/Select";
export {
  LoadingState,
  Skeleton,
  type LoadingStateProps,
  type SkeletonProps,
} from "./components/Skeleton";
export { ToastProvider, type ToastProviderProps } from "./components/Toast";
export { useToast, type StatusTone, type ToastMessage } from "./components/toast-context";
export { UserMenu, type UserMenuProps, type UserMenuUser } from "./components/UserMenu";
export { ZelligeLattice, ZelligeStrip, type ZelligeProps } from "./components/Zellige";
