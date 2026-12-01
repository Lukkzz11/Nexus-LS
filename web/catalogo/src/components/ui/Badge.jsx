import { forwardRef } from "react";
import { cn } from "../../utils/cn";

const badgeVariants = {
  success: "bg-emerald-50 text-emerald-700 border-emerald-200",
  warning: "bg-amber-50 text-amber-800 border-amber-200",
  amber: "bg-amber-50 text-amber-800 border-amber-200",
  danger: "bg-red-50 text-red-700 border-red-200",
  info: "bg-teal-50 text-teal-800 border-teal-200",
  purple: "bg-violet-50 text-violet-700 border-violet-200",
  indigo: "bg-indigo-50 text-indigo-700 border-indigo-200",
  pink: "bg-pink-50 text-pink-700 border-pink-200",
  subtle: "bg-zinc-100 text-zinc-700 border-zinc-200",
  neutral: "bg-zinc-100 text-zinc-700 border-zinc-200",
  outline: "bg-white text-zinc-700 border-zinc-300"
};

const dotColors = {
  success: "bg-emerald-400",
  warning: "bg-amber-400",
  amber: "bg-amber-400",
  danger: "bg-rose-400",
  info: "bg-sky-400",
  purple: "bg-violet-400",
  indigo: "bg-indigo-400",
  pink: "bg-pink-400",
  subtle: "bg-slate-400",
  neutral: "bg-slate-400",
  outline: "bg-slate-400"
};

// Selos em caixa normal (sem CAIXA ALTA): o estado é lido pela cor e pelo texto, não pelo grito.
export const Badge = forwardRef(
  (
    {
      className,
      variant = "neutral",
      size = "md",
      withDot = false,
      pulseDot = false,
      children,
      ...props
    },
    ref
  ) => {
    const sizeClasses = {
      sm: "text-[11px] px-2 py-0.5 gap-1",
      md: "text-xs px-2.5 py-1 gap-1.5"
    };

    return (
      <span
        ref={ref}
        className={cn(
          "inline-flex items-center font-semibold rounded-full border select-none whitespace-nowrap",
          badgeVariants[variant] || badgeVariants.neutral,
          sizeClasses[size] || sizeClasses.md,
          className
        )}
        {...props}
      >
        {withDot && (
          <span
            className={cn(
              "w-1.5 h-1.5 rounded-full shrink-0",
              dotColors[variant] || dotColors.neutral,
              pulseDot && "animate-pulse"
            )}
          />
        )}
        {children}
      </span>
    );
  }
);

Badge.displayName = "Badge";
export default Badge;
