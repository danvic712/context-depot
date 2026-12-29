import { isAxiosError } from "axios";

/** Keep a conflict separate from validation, permissions and transient network failures. */
export function projectFailure(error: unknown) {
  const status = isAxiosError(error) ? error.response?.status : undefined;
  if (status === 409) return "projectConflict";
  if (status === 400 || status === 422) return "projectInvalid";
  if (status === 401 || status === 403 || status === 404)
    return "projectUnavailable";
  return "projectError";
}
