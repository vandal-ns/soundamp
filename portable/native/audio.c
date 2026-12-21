// Narrow ABI around miniaudio. One decoder and one stereo output per session.
// Only the render thread advances the decoder. Seek and teardown stop the device first.
#define MA_NO_ENCODING
#define MA_NO_ENGINE
#define MA_NO_RESOURCE_MANAGER
#define MA_NO_NODE_GRAPH
#define MINIAUDIO_IMPLEMENTATION
#include "miniaudio.h"
#include <math.h>
#include <stdatomic.h>
#include <stdlib.h>
#include <string.h>

#define RATE 48000
#define API __attribute__((visibility("default")))
typedef struct {
    double b0,b1,b2,a1,a2,z1[2],z2[2];
    int db;
} band;

typedef struct {
    ma_decoder decoder;
    ma_device device;
    int live;
    ma_uint64 length;
    _Atomic ma_uint64 cursor;
    atomic_int end, levels[10];
    _Atomic float gain;
    band bands[10];
} player;

static void tune(band* f, int index, int db)
{
    if (f->db == db) return;
    memset(f,0,sizeof(*f));
    f->db = db;
    if (!db) return;
    double w = 6.283185307179586 * (31.25 * (1 << index)) / RATE;
    double a = pow(10.0,db/40.0), alpha = sin(w)/2.82842712474619;
    double norm = 1.0 / (1.0+alpha/a);
    f->b0 = (1.0+alpha*a)*norm;
    f->b1 = f->a1 = -2.0*cos(w)*norm;
    f->b2 = (1.0-alpha*a)*norm;
    f->a2 = (1.0-alpha/a)*norm;
}

static void render(player* p, float* samples, ma_uint32 frames)
{
    ma_uint64 n = 0;
    memset(samples,0,sizeof(float)*frames*2);
    if (atomic_load(&p->end)) return;
    ma_result result = ma_decoder_read_pcm_frames(&p->decoder,samples,frames,&n);
    float gain = atomic_load(&p->gain);
    for (int i=0;i<10;i++) tune(&p->bands[i],i,atomic_load(&p->levels[i]));
    for (ma_uint64 j=0;j<n*2;j++) {
        int ch = j & 1;
        double v = samples[j]*gain;
        for (int i=0;i<10;i++) {
            band* f = &p->bands[i];
            if (f->db == 0) continue;
            double y = f->b0*v + f->z1[ch];
            f->z1[ch] = f->b1*v - f->a1*y + f->z2[ch];
            f->z2[ch] = f->b2*v - f->a2*y;
            v = y;
        }
        samples[j] = v>1 ? 1 : v< -1 ? -1 : (float)v;
    }
    atomic_fetch_add(&p->cursor,n);
    if (result != MA_SUCCESS && result != MA_AT_END) atomic_store(&p->end,-1);
    else if (!n) atomic_store(&p->end,1);
}

static void callback(ma_device* device,void* out,const void* in,ma_uint32 frames)
{
    (void)in;
    render((player*)device->pUserData,(float*)out,frames);
}

API void sa_close(player* p)
{
    if (!p) return;
    if (p->live) ma_device_uninit(&p->device);
    ma_decoder_uninit(&p->decoder);
    free(p);
}

API player* sa_open(const char* path,int offline,int* output_error)
{
    *output_error=0;
    player* p = calloc(1,sizeof(*p));
    if (!p) return NULL;
    atomic_init(&p->gain,1.0f);
    atomic_init(&p->cursor,0);
    atomic_init(&p->end,0);
    for (int i=0;i<10;i++) atomic_init(&p->levels[i],0);
    ma_decoder_config cfg = ma_decoder_config_init(ma_format_f32,2,RATE);
    if (ma_decoder_init_file(path,&cfg,&p->decoder) != MA_SUCCESS) { free(p); return NULL; }
    if (ma_decoder_get_length_in_pcm_frames(&p->decoder,&p->length)!=MA_SUCCESS || !p->length) {
        sa_close(p); return NULL;
    }
    if (!offline) {
        ma_device_config dc = ma_device_config_init(ma_device_type_playback);
        dc.playback.format = ma_format_f32;
        dc.playback.channels = 2;
        dc.sampleRate = RATE;
        dc.pUserData = p;
        dc.dataCallback = callback;
#ifdef __APPLE__
        // A null backend would run the clock without delivering audio to the Mac.
        const ma_backend backend = ma_backend_coreaudio;
        ma_result rc = ma_device_init_ex(&backend,1,NULL,&dc,&p->device);
#else
        ma_result rc = ma_device_init(NULL,&dc,&p->device);
#endif
        if (rc!=MA_SUCCESS) { *output_error=rc; sa_close(p); return NULL; }
        p->live = 1;
    }
    return p;
}

API int sa_play(player* p) { return p->live && ma_device_start(&p->device)==MA_SUCCESS; }
API void sa_pause(player* p) { if (p->live) ma_device_stop(&p->device); }
API double sa_duration(player* p) { return (double)p->length / RATE; }
API double sa_position(player* p) { return (double)atomic_load(&p->cursor) / RATE; }
API int sa_state(player* p) { return atomic_load(&p->end); }
API int sa_seek(player* p,double seconds)
{
    int playing = p->live && ma_device_is_started(&p->device);
    if (playing && ma_device_stop(&p->device)!=MA_SUCCESS) return 0;
    ma_uint64 target = (ma_uint64)(seconds*RATE);
    if (target>=p->length) target=p->length-1;
    if (ma_decoder_seek_to_pcm_frame(&p->decoder,target)!=MA_SUCCESS) return 0;
    memset(p->bands,0,sizeof(p->bands));
    atomic_store(&p->end,0);
    atomic_store(&p->cursor,target);
    return !playing || sa_play(p);
}

API void sa_mix(player* p,double volume,const int* levels)
{
    atomic_store(&p->gain,(float)(volume*pow(10.0,levels[0]/20.0)));
    for (int i=0;i<10;i++) atomic_store(&p->levels[i],levels[i+1]);
}

// Exercise the production decoder and DSP without opening a sound device on CI.
API double sa_probe(player* p)
{
    if (p->live) return -1;
    float samples[2048];
    double energy=0;
    for (int i=0;i<12;i++) {
        render(p,samples,1024);
        for (int j=0;j<2048;j++) energy+=samples[j]*samples[j];
    }
    return sqrt(energy / (12*2048));
}
