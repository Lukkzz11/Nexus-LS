import { forwardRef } from "react";
import { cn } from "../../utils/cn";
import { Loader2 } from "lucide-react";

// Hierarquia: primary = a ação principal da tela (uma por região); secondary/outline = apoio;
// ghost = ações discretas; danger = destrutivas; success = confirmações finais (ex.: finalizar venda).
const buttonVariants = {
  primary:
    "bg-zinc-900 hover:bg-zinc-800 text-white font-medium border border-zinc-900 shadow-[0_1px_2px_rgba(0,0,0,0.06)]",
  secondary:
    "bg-zinc-100 hover:bg-zinc-200/80 text-zinc-900 font-medium border border-zinc-200",
  outline:
    "bg-white hover:bg-zinc-50 text-zinc-800 font-medium border border-zinc-300 hover:border-zinc-400",
  ghost:
    "bg-transparent hover:bg-zinc-100 text-zinc-600 hover:text-zinc-900 font-medium border border-transparent",
  danger:
    "bg-red-600 hover:bg-red-700 text-white font-medium border border-transparent",
  warning:
    "bg-amber-50 hover:bg-amber-100 text-amber-800 font-medium border border-amber-200",
  success:
    "bg-teal-600 hover:bg-teal-700 text-white font-medium border border-transparent"
};

// Em telas de toque (tablet/celular) os alvos têm no mínimo 40 px
const buttonSizes = {
  sm: "h-8 px-3 text-[13px] rounded-md gap-1.5 pointer-coarse:min-h-10",
  md: "h-10 px-4 text-sm rounded-lg gap-2 pointer-coarse:min-h-11",
  lg: "h-12 px-6 text-base rounded-xl gap-2.5",
  icon: "h-10 w-10 p-0 rounded-lg justify-center pointer-coarse:h-11 pointer-coarse:w-11",
  iconSm: "h-8 w-8 p-0 rounded-md justify-center pointer-coarse:h-10 pointer-coarse:w-10"
};

export const Button = forwardRef(
  (
    {
      className,
      variant = "primary",
      size = "md",
      isLoading = false,
      disabled = false,
      leftIcon,
      rightIcon,
      children,
      type = "button",
      ...props
    },
    ref
  ) => {
    const isActuallyDisabled = disabled || isLoading;

    return (
      <button
        ref={ref}
        type={type}
        disabled={isActuallyDisabled}
        className={cn(
          "inline-flex items-center justify-center whitespace-nowrap transition-colors duration-150 select-none cursor-pointer outline-none focus-visible:ring-2 focus-visible:ring-teal-600/40 focus-visible:ring-offset-1 focus-visible:ring-offset-white active:scale-[0.99]",
          buttonVariants[variant] || buttonVariants.primary,
          buttonSizes[size] || buttonSizes.md,
          isActuallyDisabled && "opacity-50 cursor-not-allowed pointer-events-none",
          className
        )}
        aria-busy={isLoading}
        {...props}
      >
        {isLoading ? (
          <>
            <Loader2 className="w-4 h-4 animate-spin text-current shrink-0" />
            {children && <span>{children}</span>}
          </>
        ) : (
          <>
            {leftIcon && <span className="shrink-0">{leftIcon}</span>}
            {children}
            {rightIcon && <span className="shrink-0">{rightIcon}</span>}
          </>
        )}
      </button>
    );
  }
);

Button.displayName = "Button";
export default Button;
