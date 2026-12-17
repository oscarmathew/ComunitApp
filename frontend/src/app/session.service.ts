import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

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
