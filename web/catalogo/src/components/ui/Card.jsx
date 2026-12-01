import { forwardRef } from "react";
import { cn } from "../../utils/cn";

export const Card = forwardRef(
  ({ className, variant = "default", style, children, ...props }, ref) => {
    const variants = {
      default:
        "bg-white border border-zinc-200 shadow-[0_1px_2px_rgba(15,23,42,0.04)] rounded-xl transition-colors duration-150",
      interactive:
        "bg-white border border-zinc-200 shadow-[0_1px_2px_rgba(15,23,42,0.04)] rounded-xl hover:border-zinc-300 transition-colors duration-150 cursor-pointer",
      subtle:
        "bg-white border border-zinc-200 rounded-xl transition-colors duration-150",
      flat:
        "bg-zinc-50 border border-zinc-200 rounded-xl transition-colors duration-150"
    };

    return (
      <div
        ref={ref}
        className={cn(variants[variant] || variants.default, className)}
        style={style}
        {...props}
      >
        {children}
      </div>
    );
  }
);
Card.displayName = "Card";

export const CardHeader = forwardRef(({ className, style, children, ...props }, ref) => (
  <div
    ref={ref}
    className={cn("flex flex-col space-y-1.5 p-5 border-b border-slate-800/60", className)}
    style={{ borderColor: "var(--border-subtle, rgba(255, 255, 255, 0.08))", ...style }}
    {...props}
  >
    {children}
  </div>
));
CardHeader.displayName = "CardHeader";

export const CardTitle = forwardRef(({ className, style, children, ...props }, ref) => (
  <h3
    ref={ref}
    className={cn("text-lg font-semibold text-white", className)}
    style={{ color: "var(--text-heading, #ffffff)", ...style }}
    {...props}
  >
    {children}
  </h3>
));
CardTitle.displayName = "CardTitle";

export const CardDescription = forwardRef(({ className, style, children, ...props }, ref) => (
  <p
    ref={ref}
    className={cn("text-xs text-slate-400 font-normal", className)}
    style={style}
    {...props}
  >
    {children}
  </p>
));
CardDescription.displayName = "CardDescription";

export const CardContent = forwardRef(({ className, style, children, ...props }, ref) => (
  <div ref={ref} className={cn("p-5", className)} style={style} {...props}>
    {children}
  </div>
));
CardContent.displayName = "CardContent";

export const CardFooter = forwardRef(({ className, style, children, ...props }, ref) => (
  <div
    ref={ref}
    className={cn("flex items-center p-5 pt-0 border-t border-slate-800/60 mt-4", className)}
    style={{ borderColor: "var(--border-subtle, rgba(255, 255, 255, 0.08))", ...style }}
    {...props}
  >
    {children}
  </div>
));
CardFooter.displayName = "CardFooter";

export default Card;
