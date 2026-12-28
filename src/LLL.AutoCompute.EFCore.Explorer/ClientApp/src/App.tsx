import React from "react";
import { Route, Routes, Navigate, useLocation } from "react-router-dom";
import { AppShell } from "./components/AppShell";
import { ComputedGraph } from "./components/ComputedGraph";
import { EntityItemDetails } from "./components/EntityItemDetails";
import { EntityItemList } from "./components/EntityItemList";
import { EntitySchemaDetails } from "./components/EntitySchemaDetails";
import { EntitySchemaList } from "./components/EntitySchemaList";

// Record links used to point to this screen
function SchemaGraph() {
  const params = new URLSearchParams(useLocation().search);
  const entity = params.get("entity");
  const id = params.get("id");
  return entity && id
    ? <Navigate to={`/${encodeURIComponent(entity)}/items/${encodeURIComponent(id)}`} replace />
    : <ComputedGraph />;
}

// The graph used to live at /graph
function GraphRedirect() {
  const { search } = useLocation();
  return <Navigate to={{ pathname: "/", search }} replace />;
}

export default function App() {
  return (
    <AppShell>
      <Routes>
        <Route path="/" element={<SchemaGraph />} />
        <Route path="graph" element={<GraphRedirect />} />
        <Route path="computeds" element={<Navigate to="/?view=table" replace />} />
        <Route path="entities" element={<EntitySchemaList />} />
        <Route path=":name/schema" element={<EntitySchemaDetails />} />
        <Route path=":name/items" element={<EntityItemList />} />
        <Route path=":name/items/:id" element={<EntityItemDetails />} />
      </Routes>
    </AppShell>
  );
}
