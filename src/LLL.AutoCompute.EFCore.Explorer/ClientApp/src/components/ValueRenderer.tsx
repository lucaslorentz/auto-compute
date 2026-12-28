import { Typography } from "@mui/material";
import React from "react";
import type { EntEnumItemModel } from "../models";

export function formatValue(
  value: any,
  property: {
    clrType: string;
    enumItems?: Record<string, EntEnumItemModel | undefined> | null;
  },
): string | null {
  if (value === null || value === undefined) return null;

  if (property.enumItems) {
    return property.enumItems[String(value)]?.label ?? String(value);
  }

  const type = property.clrType.toLowerCase();

  if (type.includes("boolean")) return String(value).toLowerCase();

  if (type.includes("datetime") || type.includes("dateonly")) {
    const date = new Date(value);
    if (!isNaN(date.getTime())) {
      const iso = date.toJSON();
      return type.includes("dateonly")
        ? iso.substring(0, 10)
        : iso.replace("T", " ").substring(0, 19);
    }
  }

  return typeof value === "object" ? JSON.stringify(value) : String(value);
}

export function ValueRenderer({
  value,
  property,
}: {
  value: any;
  property: {
    clrType: string;
    enumItems?: Record<string, EntEnumItemModel | undefined> | null;
  };
}) {
  const text = formatValue(value, property);

  return text === null ? (
    <Typography
      variant="caption"
      sx={{ fontStyle: "italic", color: "text.disabled" }}
    >
      null
    </Typography>
  ) : (
    <Typography variant="body2">{text}</Typography>
  );
}
