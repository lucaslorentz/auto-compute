import React from "react";
import { Route, Routes } from "react-router-dom";
import { AppShell } from "./components/AppShell";
import { ComputedGraph } from "./components/ComputedGraph";
import { EntityItemDetails } from "./components/EntityItemDetails";
import { EntityItemList } from "./components/EntityItemList";
import { EntitySchemaDetails } from "./components/EntitySchemaDetails";
import { EntitySchemaList } from "./components/EntitySchemaList";
import { RecordsGraph } from "./components/RecordsGraph";

export default function App() {
  return (
    <AppShell>
      <Routes>
        <Route path="/" element={<ComputedGraph />} />
        <Route path="records" element={<RecordsGraph />} />
        <Route path="entities" element={<EntitySchemaList />} />
        <Route path=":name/schema" element={<EntitySchemaDetails />} />
        <Route path=":name/items" element={<EntityItemList />} />
        <Route path=":name/items/:id" element={<EntityItemDetails />} />
      </Routes>
    </AppShell>
  );
}
