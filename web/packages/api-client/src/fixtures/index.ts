// DEV AND TEST ONLY — never import from production code (ESLint no-restricted-imports `**/fixtures/**`,
// CRM check-dist marker). Fake CRM API v1 with synthetic data.
export {
  createFakeApi,
  demoCompanies,
  demoData,
  demoPassphrase,
  demoUsers,
  fakeApiMarker,
  fakeRolePermissions,
  type FakeAccount,
  type FakeApi,
  type FakeApiOptions,
  type FakeCompany,
  type FakeResponse,
  type FakeUser,
  type RecordedRequest,
  type RequestMatch,
} from "./fake-server";
