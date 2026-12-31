#define NOMINMAX
#define ORT_API_MANUAL_INIT
#include "onnxruntime_cxx_api.h"
#include <algorithm>
#include <array>
#include <audioclient.h>
#include <cmath>
#include <complex>
#include <cstdio>
#include <mmdeviceapi.h>
#include <psapi.h>
#include <vector>
#include <windows.h>
#include <wrl/client.h>
using namespace std;
using Microsoft::WRL::ComPtr;
using C = complex<float>;
const int N = 6144, M = 2048, F = 3072, T = 256, H = 1024, S = N + H * (T - 1);
static void check(HRESULT h) {
  if (FAILED(h))
    throw h;
}
struct Frame {
  float a, b;
};
vector<Frame> capture(double &start, int &rate) {
  ComPtr<IMMDeviceEnumerator> devices;
  ComPtr<IMMDevice> speaker;
  ComPtr<IAudioClient> client;
  ComPtr<IAudioCaptureClient> reader;
  check(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL,
                         IID_PPV_ARGS(&devices)));
  check(devices->GetDefaultAudioEndpoint(eRender, eMultimedia, &speaker));
  check(speaker->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr,
                          (void **)client.GetAddressOf()));
  WAVEFORMATEX *fmt = nullptr;
  check(client->GetMixFormat(&fmt));
  rate = fmt->nSamplesPerSec;
  int channels = fmt->nChannels;
  bool fp =
      fmt->wFormatTag == WAVE_FORMAT_IEEE_FLOAT ||
      (fmt->wFormatTag == WAVE_FORMAT_EXTENSIBLE &&
       reinterpret_cast<WAVEFORMATEXTENSIBLE *>(fmt)->SubFormat.Data1 == 3);
  if (rate < 16000 || rate > 384000 || channels < 1 ||
      fmt->wBitsPerSample != (fp ? 32 : 16))
    throw 1;
  check(client->Initialize(AUDCLNT_SHAREMODE_SHARED,
                           AUDCLNT_STREAMFLAGS_LOOPBACK, 3000000, 0, fmt,
                           nullptr));
  CoTaskMemFree(fmt);
  check(client->GetService(IID_PPV_ARGS(&reader)));
  vector<Frame> data;
  size_t need = size_t(S * double(rate) / 44100) + 3;
  data.reserve(need + rate);
  check(client->Start());
  auto until = GetTickCount64() + 9000;
  while (data.size() < need) {
    if (GetTickCount64() > until)
      throw 2;
    UINT32 size = 0;
    check(reader->GetNextPacketSize(&size));
    if (!size) {
      Sleep(15);
      continue;
    }
    BYTE *buf;
    DWORD flags;
    UINT64 pos, stamp;
    check(reader->GetBuffer(&buf, &size, &flags, &pos, &stamp));
    if ((flags & AUDCLNT_BUFFERFLAGS_TIMESTAMP_ERROR) ||
        (!data.empty() && (flags & AUDCLNT_BUFFERFLAGS_DATA_DISCONTINUITY)))
      throw 3;
    if (data.empty())
      start = stamp / 10000.;
    if (abs(stamp / 10000. - start - data.size() * 1000. / rate) > 55)
      throw 4;
    for (UINT32 j = 0; j < size; j++) {
      auto read = [&](int c) {
        int k = j * channels + c;
        return (flags & AUDCLNT_BUFFERFLAGS_SILENT) ? 0.f
               : fp                                 ? ((float *)buf)[k]
                    : ((short *)buf)[k] / 32768.f;
      };
      data.push_back({read(0), read(channels > 1 ? 1 : 0)});
    }
    check(reader->ReleaseBuffer(size));
  }
  client->Stop();
  return data;
}
void transform(const vector<Frame> &data, int rate, vector<float> &x) {
  vector<float> sound(2 * S), window(N);
  vector<C> root(N), work(N);
  float peak = 0;
  for (int i = 0; i < S; i++) {
    double p = i * double(rate) / 44100;
    int j = int(p);
    float f = float(p - j);
    sound[i] = data[j].a * (1 - f) + data[j + 1].a * f;
    sound[S + i] = data[j].b * (1 - f) + data[j + 1].b * f;
    peak = max(peak, max(abs(sound[i]), abs(sound[S + i])));
  }
  if (!(peak > .0001f))
    throw 5;
  for (int i = 0; i < N; i++) {
    root[i] = polar(1.f, float(-6.283185307179586 * i / N));
    window[i] = (.5f - .5f * root[i].real()) * .85f / peak;
  }
  vector<int> rev(M);
  for (int i = 1; i < M; i++)
    rev[i] = (rev[i / 2] >> 1) | ((i & 1) << 10);
  for (int ch = 0; ch < 2; ch++)
    for (int t = 0; t < T; t++) {
      for (int r = 0; r < 3; r++) {
        C *w = &work[r * M];
        for (int i = 0; i < M; i++) {
          int k = i * 3 + r;
          w[rev[i]] = sound[ch * S + t * H + k] * window[k];
        }
        for (int len = 2; len <= M; len *= 2)
          for (int j = 0; j < M; j += len)
            for (int m = 0; m < len / 2; m++) {
              C u = w[j + m], v = w[j + m + len / 2] * root[m * (N / len)];
              w[j + m] = u + v;
              w[j + m + len / 2] = u - v;
            }
      }
      for (int k = 3; k < F; k++) {
        int i = k % M;
        C v = work[i] + work[M + i] * root[k] + work[M * 2 + i] * root[k * 2];
        int ix = (2 * ch * F + k) * T + t;
        x[ix] = v.real();
        x[ix + F * T] = v.imag();
      }
    }
}
int wmain() {
  SetPriorityClass(GetCurrentProcess(), BELOW_NORMAL_PRIORITY_CLASS);
  try {
    check(CoInitializeEx(nullptr, COINIT_MULTITHREADED));
    int rate;
    double start;
    auto samples = capture(start, rate);
    printf("READY %.3f\n", start);
    fflush(stdout);
    vector<float> x(4 * F * T);
    transform(samples, rate, x);
    wchar_t path[32768];
    GetModuleFileNameW(nullptr, path, 32768);
    wstring dir(path);
    dir.resize(dir.find_last_of(L"\\/") + 1);
    auto dll = LoadLibraryExW((dir + L"onnxruntime.dll").c_str(), nullptr,
                              LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR |
                                  LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!dll)
      return 11;
    auto get = (decltype(&OrtGetApiBase))GetProcAddress(dll, "OrtGetApiBase");
    if (!get)
      return 12;
    auto api = get()->GetApi(ORT_API_VERSION);
    if (!api)
      return 13;
    Ort::InitApi(api);
    Ort::Env env(ORT_LOGGING_LEVEL_ERROR, "Luma");
    Ort::SessionOptions opt;
    opt.SetIntraOpNumThreads(1);
    opt.SetInterOpNumThreads(1);
    opt.DisableCpuMemArena();
    opt.AddConfigEntry("session.intra_op.allow_spinning", "0");
    Ort::Session net(env, (dir + L"voice.onnx").c_str(), opt);
    int64_t shape[] = {1, 4, F, T};
    auto mem = Ort::MemoryInfo::CreateCpu(OrtArenaAllocator, OrtMemTypeDefault);
    auto input =
        Ort::Value::CreateTensor<float>(mem, x.data(), x.size(), shape, 4);
    const char *in = "input", *out = "output";
    auto result = net.Run(Ort::RunOptions{nullptr}, &in, &input, 1, &out, 1);
    auto output = result.at(0).GetTensorTypeAndShapeInfo();
    if (output.GetElementType() != ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT ||
        output.GetShape() != vector<int64_t>{1, 4, F, T})
      return 14;
    auto y = result[0].GetTensorData<float>();
    vector<float> voice(T * 420), flux(T);
    for (int f = 30; f < 450; f++)
      for (int t = 0; t < T; t++) {
        int i = f * T + t;
        auto residual = [&](int j) { return x[j] - 1.022f * y[j]; };
        voice[(f - 30) * T + t] =
            .5f * abs(C(residual(i) + residual(i + 2 * F * T),
                        residual(i + F * T) + residual(i + 3 * F * T)));
      }
    auto sorted = voice;
    auto it = sorted.begin() + sorted.size() * 85 / 100;
    nth_element(sorted.begin(), it, sorted.end());
    float scale = *it + .00001f;
    for (int i = 0; i < 420; i++) {
      float prev = 0;
      for (int t = 0; t < T; t++) {
        float cur = log1pf(voice[i * T + t] / scale);
        flux[t] += max(0.f, cur - prev);
        prev = cur;
      }
    }
    printf("FLUX");
    for (int t = 1; t < T; t++)
      printf(" %.4f", flux[t]);
    printf("\n");
    return 0;
  } catch (int code) {
    return code;
  } catch (...) {
    return 10;
  }
}
