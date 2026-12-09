import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import CategoriesView from '../CategoriesView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  createCategory,
  deleteCategory,
  listCategories,
  updateCategory,
} from '../../../services/categoriesApi'

vi.mock('../../../services/categoriesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/categoriesApi')>()
  return {
    ...actual,
    listCategories: vi.fn(),
    createCategory: vi.fn(),
    updateCategory: vi.fn(),
    deleteCategory: vi.fn(),
  }
})

const work = { id: 'aaaaaaaa-0000-0000-0000-000000000001', name: 'Work', color: '#1A2B3C', createdAtUtc: '' }
const home = { id: 'aaaaaaaa-0000-0000-0000-000000000002', name: 'Home', color: null, createdAtUtc: '' }

async function mountView() {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/tasks/categories')
  await router.isReady()

  const wrapper = mount(CategoriesView, { global: { plugins: [router, createPinia()] } })
  await flushPromises()
  return wrapper
}

describe('CategoriesView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(listCategories).mockResolvedValue([work, home])
  })

  it('lists the categories', async () => {
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="category-list"]').text()).toContain('Work')
    expect(wrapper.find('[data-testid="category-list"]').text()).toContain('Home')
  })

  it('shows the duplicate-name field error from the server', async () => {
    vi.mocked(createCategory).mockRejectedValue(
      new ApiError('duplicate', {
        status: 400,
        errors: { name: ['A category with this name already exists.'] },
      }),
    )
    const wrapper = await mountView()

    await wrapper.find('[data-testid="category-name-input"]').setValue('Work')
    await wrapper.find('[data-testid="category-name-input"]').element.closest('form')!.dispatchEvent(new Event('submit'))
    await flushPromises()

    expect(wrapper.find('[data-testid="category-name-error"]').text()).toBe(
      'A category with this name already exists.',
    )
    expect(wrapper.find('[data-testid="category-name-input"]').attributes('aria-invalid')).toBe(
      'true',
    )
  })

  it('creates a category and clears the form', async () => {
    vi.mocked(createCategory).mockResolvedValue({
      id: 'aaaaaaaa-0000-0000-0000-000000000003',
      name: 'Admin',
      color: null,
      createdAtUtc: '',
    })
    const wrapper = await mountView()

    await wrapper.find('[data-testid="category-name-input"]').setValue('Admin')
    await wrapper.find('[data-testid="category-name-input"]').element.closest('form')!.dispatchEvent(new Event('submit'))
    await flushPromises()

    expect(createCategory).toHaveBeenCalledWith({ name: 'Admin', color: null })
    expect((wrapper.find('[data-testid="category-name-input"]').element as HTMLInputElement).value).toBe('')
    expect(wrapper.find('[data-testid="category-list"]').text()).toContain('Admin')
  })

  it('renames a category', async () => {
    vi.mocked(updateCategory).mockResolvedValue({ ...work, name: 'Job' })
    const wrapper = await mountView()

    await wrapper.find(`[aria-label="Edit ${work.name}"]`).trigger('click')
    await wrapper.find(`#edit-name-${work.id}`).setValue('Job')
    await wrapper.find('form.flex').trigger('submit')
    await flushPromises()

    expect(updateCategory).toHaveBeenCalledWith(work.id, { name: 'Job', color: '#1A2B3C' })
    expect(wrapper.find('[data-testid="category-list"]').text()).toContain('Job')
  })

  it('asks before deleting a category and explains what happens to its tasks', async () => {
    vi.mocked(deleteCategory).mockResolvedValue(undefined)
    const wrapper = await mountView()

    await wrapper.find(`[aria-label="Delete ${work.name}"]`).trigger('click')
    const confirmation = wrapper.find('[data-testid="category-delete-confirmation"]')
    expect(confirmation.text()).toContain('become uncategorized')
    expect(deleteCategory).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="category-delete-confirm"]').trigger('click')
    await flushPromises()

    expect(deleteCategory).toHaveBeenCalledWith(work.id)
    expect(wrapper.find('[data-testid="category-list"]').text()).not.toContain('Work')
  })

  it('shows an error when the list fails, with a retry', async () => {
    vi.mocked(listCategories).mockRejectedValueOnce(new ApiError('API down', { status: 500 }))
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="categories-error"]').text()).toContain('API down')

    await wrapper.find('[data-testid="categories-error"] button').trigger('click')
    await flushPromises()
    expect(wrapper.find('[data-testid="category-list"]').exists()).toBe(true)
  })

  it('shows every field error of one 400 at once (name and color)', async () => {
    vi.mocked(createCategory).mockRejectedValue(
      new ApiError('rejected', {
        status: 400,
        errors: {
          name: ['Name is required.'],
          color: ['Color must be #RRGGBB.'],
        },
      }),
    )
    const wrapper = await mountView()

    await wrapper.find('[data-testid="category-name-input"]').setValue('Work')
    await wrapper.find('[data-testid="category-name-input"]').element.closest('form')!.dispatchEvent(new Event('submit'))
    await flushPromises()

    expect(wrapper.find('[data-testid="category-name-error"]').text()).toBe('Name is required.')
    expect(wrapper.find('[data-testid="category-color-error"]').text()).toBe('Color must be #RRGGBB.')
  })

  // Mandatory 1: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const wrapper = await mountView()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="categories-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="category-list"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })

  // Mandatory 3: a hostile category name renders literally.
  it('renders a hostile category name literally', async () => {
    const hostile = '<img src=x onerror=alert(1)> <script>alert(2)</script>'
    vi.mocked(listCategories).mockResolvedValue([{ ...work, name: hostile }])
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="category-list"]').text()).toContain(hostile)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })
})
