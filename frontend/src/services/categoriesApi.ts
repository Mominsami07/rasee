/**
 * Typed client for the Categories API
 * (`backend/src/PersonalExecutive.Api/Modules/Tasks/CategoryEndpoints.cs`).
 * Every function throws `ApiError` on failure (see `http.ts`).
 */

import { requestJson, type ApiRequestOptions } from './http'

export interface Category {
  id: string
  name: string
  /** `#RRGGBB` or null. */
  color: string | null
  createdAtUtc: string
}

export interface CategoryInput {
  name: string
  color: string | null
}

export type CategoriesApiOptions = Pick<ApiRequestOptions, 'fetchImpl' | 'signal'>

export async function listCategories(options: CategoriesApiOptions = {}): Promise<Category[]> {
  return requestJson<Category[]>('/categories', options)
}

export async function createCategory(
  input: CategoryInput,
  options: CategoriesApiOptions = {},
): Promise<Category> {
  return requestJson<Category>('/categories', { method: 'POST', body: input, ...options })
}

export async function updateCategory(
  id: string,
  input: CategoryInput,
  options: CategoriesApiOptions = {},
): Promise<Category> {
  return requestJson<Category>(`/categories/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: input,
    ...options,
  })
}

export async function deleteCategory(id: string, options: CategoriesApiOptions = {}): Promise<void> {
  await requestJson<void>(`/categories/${encodeURIComponent(id)}`, { method: 'DELETE', ...options })
}
