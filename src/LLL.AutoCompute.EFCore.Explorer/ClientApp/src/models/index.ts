// TypeScript models matching the C# DTOs

export interface EntModel {
  name: string;
}

export interface EntDetailsModel {
  name: string;
  properties: EntPropertyModel[];
  navigations: EntNavigationModel[];
  methods: EntMethodModel[];
  observers: EntObserverModel[];
}

export interface EntPropertyModel {
  name: string;
  isPrimaryKey: boolean;
  isShadow: boolean;
  clrType: string;
  computed: EntComputedModel | null;
  enumItems: Record<string, EntEnumItemModel> | null;
}

export interface EntEnumItemModel {
  value: string;
  label: string;
}

export interface EntNavigationModel {
  isOwned: boolean;
  name: string;
  isCollection: boolean;
  targetEntity: string;
  filterKey: string | null;
  computed: EntComputedModel | null;
}

export interface EntMethodModel {
  name: string;
  clrType: string;
  enumItems: Record<string, EntEnumItemModel> | null;
}

export interface EntComputedModel {
  name: string;
  entity: string;
  member: string;
  expression: string;
  rawExpression: ExpressionPart;
  dependencies: EntObservedMemberModel[] | null;
  allEntitiesDependencies: EntObservedMemberModel[] | null;
  loadedEntitiesDependencies: EntObservedMemberModel[] | null;
}

export interface EntObserverModel {
  name: string;
  entity: string;
  expression: string;
  dependencies: EntObservedMemberModel[] | null;
  allEntitiesDependencies: EntObservedMemberModel[] | null;
  loadedEntitiesDependencies: EntObservedMemberModel[] | null;
}

export interface EntObservedMemberModel {
  entityName: string;
  memberName: string;
  isNavigation: boolean;
}

export interface EntDataModel {
  id: unknown;
  propertyValues: Record<string, unknown>;
  referenceValues: Record<string, EntityReferenceModel | null>;
  computedValues: Record<string, unknown>;
  methodValues: Record<string, unknown>;
  membersConsistency: Record<string, unknown>;
  // Only when the rows were checked: the computeds that are wrong, and how many could not be checked
  wrong?: string[];
  failed?: number;
}

export interface EntListModel {
  entities: EntDataModel[];
  nextPageToken: unknown;
  hasNextPage: boolean;
}

export interface ConsistencyCheckPageModel {
  checkedCount: number;
  inconsistentCount: number;
  nextPageToken: string | null;
}

export interface ConsistencyFixPageModel {
  fixedCount: number;
  nextPageToken: string | null;
}

export interface EntityReferenceModel {
  id?: unknown;
  toStringValue?: string | null;
  count?: number | null;
}

export interface ExpressionPart {
  text: string;
  members: { name: string; body: ExpressionPart }[];
  links: { start: number; length: number; id: string }[];
}
