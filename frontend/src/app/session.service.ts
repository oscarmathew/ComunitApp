import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

// Only plain names are accepted so a header can never choose a path or a hidden file.
export function attachmentName(header: string | null): string | null {
  if (!header) return null;
  let name: string | null = null;
  const encoded = /filename\*\s*=\s*UTF-8''([^;]+)/i.exec(header);
  if (encoded) {
    try {
      name = decodeURIComponent(encoded[1].trim());
    } catch {
      name = null;
    }
  }
  if (!name) {
    const plain = /filename\s*=\s*(?:"([^"]*)"|([^;]+))/i.exec(header);
    name = plain ? (plain[1] ?? plain[2]).trim() : null;
  }
  return name && /^[\w-][\w.-]*$/.test(name) ? name : null;
}

export interface CommunitySummary {
  id: string;
  name: string;
  timeZoneId: string;
  canInvite: boolean;
  version: number;
  setupStatus?: 'Configuring' | 'Active';
}

@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly http = inject(HttpClient);

  get<T>(path: string): Promise<T> {
    return firstValueFrom(this.http.get<T>(path));
  }

  download(path: string): Promise<Blob> {
    return firstValueFrom(this.http.get(path, { responseType: 'blob' }));
  }

  async downloadNamed(path: string): Promise<{ file: Blob; name: string | null }> {
    const response = await firstValueFrom(
      this.http.get(path, { responseType: 'blob', observe: 'response' }),
    );
    return {
      file: response.body ?? new Blob(),
      name: attachmentName(response.headers.get('Content-Disposition')),
    };
  }

  communities(page = 1, search = ''): Promise<CommunitySummary[]> {
    return firstValueFrom(
      this.http.get<CommunitySummary[]>('/api/session/communities', {
        params: { page, pageSize: 50, search },
      }),
    );
  }

  capabilities(): Promise<{ canCreateCommunity: boolean; twoFactorSetupRequired?: boolean }> {
    return firstValueFrom(
      this.http.get<{ canCreateCommunity: boolean; twoFactorSetupRequired?: boolean }>(
        '/api/session/capabilities',
      ),
    );
  }

  async changeSession(action: 'login' | 'logout', body: object = {}): Promise<void> {
    await this.post('/api/session/' + action, body);
  }

  async delete<T>(path: string): Promise<T> {
    const { token } = await firstValueFrom(this.http.get<{ token: string }>('/api/session/csrf'));
    return firstValueFrom(this.http.delete<T>(path, { headers: { 'X-CSRF-TOKEN': token } }));
  }

  async postDownload(path: string): Promise<Blob> {
    const { token } = await firstValueFrom(this.http.get<{ token: string }>('/api/session/csrf'));
    return firstValueFrom(
      this.http.post(path, {}, { headers: { 'X-CSRF-TOKEN': token }, responseType: 'blob' }),
    );
  }

  async post<T>(path: string, body: object, method: 'POST' | 'PUT' = 'POST'): Promise<T> {
    const { token } = await firstValueFrom(this.http.get<{ token: string }>('/api/session/csrf'));
    return firstValueFrom(
      this.http.request<T>(method, path, {
        body,
        headers: { 'X-CSRF-TOKEN': token },
      }),
    );
  }
}
