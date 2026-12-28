import { Button, IconButton, Tooltip, type ButtonProps, type IconButtonProps } from "@mui/material";
import type { LinkProps } from "react-router-dom";

// A secondary action as an icon, named by its tooltip
export function IconAction({ title, children, ...props }: IconButtonProps & Partial<Pick<LinkProps, "to" | "target">> & { title: string; component?: React.ElementType }) {
  return (
    <Tooltip arrow title={title}>
      <span>
        <IconButton size="small" aria-label={title} {...props}>{children}</IconButton>
      </span>
    </Tooltip>
  );
}

// A secondary action whose icon alone would not say what it does
export function LabelAction({ title, children, ...props }: ButtonProps & Partial<Pick<LinkProps, "to" | "target">> & { title: string; component?: React.ElementType }) {
  return (
    <Tooltip arrow title={title}>
      <span>
        <Button size="small" variant="text" color="inherit" sx={{ textTransform: "none", color: "text.secondary" }} {...props}>{children}</Button>
      </span>
    </Tooltip>
  );
}
