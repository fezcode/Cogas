"""Rebuild this app's SVG, PNG and multi-resolution ICO assets.
Run: python tools/make-icon.py (requires Pillow and gcc/CC).
The scene below is the source of truth; exported assets are embedded by .NET.
"""
from pathlib import Path
import argparse, io, os, shutil, struct, subprocess, tempfile
from PIL import Image

APP = 'Cogas'
# Open C-shaped cog, keeping the original Cogas identity.
SCENE = [
    ['rect', [12, 12, 232, 232, 52], '#DB8297', '#934560', 0],
    ['poly', [178.912, 184.912, 176.177, 187.506, 182.178, 203.345, 160.965, 215.592, 150.249, 202.476, 142.97, 204.427, 140.247, 221.144, 115.753, 221.144, 113.03, 204.427, 105.751, 202.476, 95.035, 215.592, 73.822, 203.345, 79.823, 187.506, 74.494, 182.177, 58.655, 188.178, 46.408, 166.965, 59.524, 156.249, 57.573, 148.97, 40.856, 146.247, 40.856, 121.753, 57.573, 119.03, 59.524, 111.751, 46.408, 101.035, 58.655, 79.822, 74.494, 85.823, 79.823, 80.494, 73.822, 64.655, 95.035, 52.408, 105.751, 65.524, 113.03, 63.573, 115.753, 46.856, 140.247, 46.856, 142.97, 63.573, 150.249, 65.524, 160.965, 52.408, 182.178, 64.655, 176.177, 80.494, 178.912, 83.088, 158.406, 103.594, 155.64, 101.06, 152.664, 98.776, 149.5, 96.761, 146.173, 95.029, 142.707, 93.593, 139.129, 92.465, 135.467, 91.653, 131.748, 91.164, 128.0, 91.0, 124.252, 91.164, 120.533, 91.653, 116.871, 92.465, 113.293, 93.593, 109.827, 95.029, 106.5, 96.761, 103.336, 98.776, 100.36, 101.06, 97.594, 103.594, 95.06, 106.36, 92.776, 109.336, 90.761, 112.5, 89.029, 115.827, 87.593, 119.293, 86.465, 122.871, 85.653, 126.533, 85.164, 130.252, 85.0, 134.0, 85.164, 137.748, 85.653, 141.467, 86.465, 145.129, 87.593, 148.707, 89.029, 152.173, 90.761, 155.5, 92.776, 158.664, 95.06, 161.64, 97.594, 164.406, 100.36, 166.94, 103.336, 169.224, 106.5, 171.239, 109.827, 172.971, 113.293, 174.407, 116.871, 175.535, 120.533, 176.347, 124.252, 176.836, 128.0, 177.0, 131.748, 176.836, 135.467, 176.347, 139.129, 175.535, 142.707, 174.407, 146.173, 172.971, 149.5, 171.239, 152.664, 169.224, 155.64, 166.94, 158.406, 164.406], '#793C58', '#793C58', 0],
    ['poly', [178.912, 175.912, 176.177, 178.506, 182.178, 194.345, 160.965, 206.592, 150.249, 193.476, 142.97, 195.427, 140.247, 212.144, 115.753, 212.144, 113.03, 195.427, 105.751, 193.476, 95.035, 206.592, 73.822, 194.345, 79.823, 178.506, 74.494, 173.177, 58.655, 179.178, 46.408, 157.965, 59.524, 147.249, 57.573, 139.97, 40.856, 137.247, 40.856, 112.753, 57.573, 110.03, 59.524, 102.751, 46.408, 92.035, 58.655, 70.822, 74.494, 76.823, 79.823, 71.494, 73.822, 55.655, 95.035, 43.408, 105.751, 56.524, 113.03, 54.573, 115.753, 37.856, 140.247, 37.856, 142.97, 54.573, 150.249, 56.524, 160.965, 43.408, 182.178, 55.655, 176.177, 71.494, 178.912, 74.088, 158.406, 94.594, 155.64, 92.06, 152.664, 89.776, 149.5, 87.761, 146.173, 86.029, 142.707, 84.593, 139.129, 83.465, 135.467, 82.653, 131.748, 82.164, 128.0, 82.0, 124.252, 82.164, 120.533, 82.653, 116.871, 83.465, 113.293, 84.593, 109.827, 86.029, 106.5, 87.761, 103.336, 89.776, 100.36, 92.06, 97.594, 94.594, 95.06, 97.36, 92.776, 100.336, 90.761, 103.5, 89.029, 106.827, 87.593, 110.293, 86.465, 113.871, 85.653, 117.533, 85.164, 121.252, 85.0, 125.0, 85.164, 128.748, 85.653, 132.467, 86.465, 136.129, 87.593, 139.707, 89.029, 143.173, 90.761, 146.5, 92.776, 149.664, 95.06, 152.64, 97.594, 155.406, 100.36, 157.94, 103.336, 160.224, 106.5, 162.239, 109.827, 163.971, 113.293, 165.407, 116.871, 166.535, 120.533, 167.347, 124.252, 167.836, 128.0, 168.0, 131.748, 167.836, 135.467, 167.347, 139.129, 166.535, 142.707, 165.407, 146.173, 163.971, 149.5, 162.239, 152.664, 160.224, 155.64, 157.94, 158.406, 155.406], '#FFF4DA', '#E6CAA4', 0],
]
ROOT = Path(__file__).resolve().parents[1]
ASSET = ROOT / 'Assets'
STEM = 'icon'
HEADER = None
SIZES = (16, 24, 32, 48, 64, 128, 256)

def rgb(c):
    return tuple(int(c[i:i+2], 16) for i in (1,3,5))

def export_svg():
    parts = ['<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="0 0 256 256">', '<title>' + APP + ' application icon</title>', '<defs>']
    for i,(kind,p,c,d,minimum) in enumerate(SCENE):
        parts.append(f'<linearGradient id="g{i}" x1="0" y1="0" x2="0" y2="1"><stop stop-color="{c}"/><stop offset="1" stop-color="{d}"/></linearGradient>')
    parts.append('</defs>')
    for i,(kind,p,c,d,minimum) in enumerate(SCENE):
        fill = f'fill="url(#g{i})"'
        if kind == 'rect':
            x,y,w,h,r = p
            parts.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" {fill}/>')
        elif kind == 'circle':
            x,y,r = p
            parts.append(f'<circle cx="{x}" cy="{y}" r="{r}" {fill}/>')
        else:
            points = ' '.join(f'{p[j]},{p[j+1]}' for j in range(0,len(p),2))
            parts.append(f'<polygon points="{points}" {fill}/>')
    parts.append('</svg>')
    (ASSET / (STEM+'.svg')).write_text('\n'.join(parts)+'\n',encoding='utf8')

def renderer():
    shapes = []
    for kind,p,c,d,minimum in SCENE:
        coords = p + [0]*(186-len(p))
        shapes.append('    {%d, %d, %d, {%s}, {%s}, {%s}}' % (
            {'rect':0,'circle':1,'poly':2}[kind],len(p)//2,minimum,
            ','.join(str(v) for v in coords), ','.join(map(str,rgb(c))), ','.join(map(str,rgb(d)))))
    return r"""// Generated by tools/make-icon.py; edit the scene there, then regenerate.
#ifndef APP_ICON_H
#define APP_ICON_H
#include <math.h>
#include <stddef.h>
#include <stdint.h>
typedef struct { int kind, count, minimum; float p[186], top[3], bottom[3]; } AppIconShape;
static const AppIconShape app_icon_shapes[] = {
""" + ',\n'.join(shapes) + r"""
};
static float icon__clamp(float x, float a, float b) { return x<a?a:(x>b?b:x); }
static float icon__distance(const AppIconShape *s, float x, float y) {
    const float *p=s->p;
    if (s->kind==0) {
        float qx=fabsf(x-p[0]-p[2]/2)-(p[2]/2-p[4]);
        float qy=fabsf(y-p[1]-p[3]/2)-(p[3]/2-p[4]);
        return hypotf(fmaxf(qx,0),fmaxf(qy,0))+fminf(fmaxf(qx,qy),0)-p[4];
    }
    if (s->kind==1) return hypotf(x-p[0],y-p[1])-p[2];
    float nearest=1e9f;
    int inside=0;
    for (int i=0,j=s->count-1;i<s->count;j=i++) {
        float ax=p[2*j],ay=p[2*j+1],bx=p[2*i],by=p[2*i+1];
        float dx=bx-ax,dy=by-ay;
        float t=icon__clamp(((x-ax)*dx+(y-ay)*dy)/(dx*dx+dy*dy),0,1);
        nearest=fminf(nearest,hypotf(x-ax-t*dx,y-ay-t*dy));
        if (((ay>y)!=(by>y)) && x<(bx-ax)*(y-ay)/(by-ay)+ax) inside=!inside;
    }
    return inside?-nearest:nearest;
}
// Straight RGBA, analytic edge coverage; detail is reduced at small sizes.
static void icon_render_rgba(uint8_t *rgba, int size) {
    if (!rgba || size<=0) return;
    for (int y=0;y<size;y++) for (int x=0;x<size;x++) {
        float px=(x+0.5f)*256/size,py=(y+0.5f)*256/size;
        float color[3]={0,0,0},alpha=0;
        for (size_t i=0;i<sizeof(app_icon_shapes)/sizeof(app_icon_shapes[0]);i++) {
            const AppIconShape *s=&app_icon_shapes[i];
            if (size<s->minimum) continue;
            float a=icon__clamp(0.5f-icon__distance(s,px,py)*size/256,0,1);
            if (a<=0) continue;
            float lo=s->p[1],hi=lo+s->p[3];
            if (s->kind==1) { lo=s->p[1]-s->p[2]; hi=s->p[1]+s->p[2]; }
            if (s->kind==2) {
                hi=lo;
                for (int j=1;j<s->count;j++) { lo=fminf(lo,s->p[2*j+1]); hi=fmaxf(hi,s->p[2*j+1]); }
            }
            float t=icon__clamp((py-lo)/(hi-lo),0,1);
            for (int k=0;k<3;k++) color[k]=(s->top[k]+t*(s->bottom[k]-s->top[k]))*a+color[k]*(1-a);
            alpha=a+alpha*(1-a);
        }
        uint8_t *out=rgba+((size_t)y*size+x)*4;
        for (int k=0;k<3;k++) out[k]=alpha>0?(uint8_t)(icon__clamp(color[k]/alpha,0,255)+0.5f):0;
        out[3]=(uint8_t)(alpha*255+0.5f);
    }
}
#endif
"""

def main():
    global ASSET
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--out', type=Path, default=ROOT / 'Assets/icon.ico')
    parser.add_argument('--assets-dir', type=Path, default=ASSET)
    parser.add_argument('--png-sizes', type=int, nargs='+', default=[16,32,64,128,256,512,1024])
    args = parser.parse_args()
    if any(n < 1 or n > 1024 for n in args.png_sizes):
        parser.error('PNG sizes must be between 1 and 1024.')
    ASSET = args.assets_dir
    ASSET.mkdir(parents=True, exist_ok=True)
    export_svg()
    header=renderer()
    if HEADER:
        (ROOT / HEADER).write_text(header,encoding='utf8')
    cc=os.environ.get('CC') or shutil.which('gcc') or shutil.which('cc')
    if not cc: raise SystemExit('Install gcc or set CC to a C compiler.')
    with tempfile.TemporaryDirectory(prefix='app-icon-') as folder:
        tmp=Path(folder)
        (tmp/'icon.h').write_text(header,encoding='utf8')
        (tmp/'render.c').write_text('#include "icon.h"\n#include <stdio.h>\n#include <stdlib.h>\nint main(int argc,char **argv) { if(argc!=3)return 1; int n=atoi(argv[1]); if(n<1 || n>1024)return 1; uint8_t *p=malloc((size_t)n*n*4); if(!p)return 1; icon_render_rgba(p,n); FILE *f=fopen(argv[2],"wb"); if(!f){free(p);return 1;} size_t count=fwrite(p,4,(size_t)n*n,f); int ok=fclose(f); free(p); return count==(size_t)n*n && ok==0?0:1; }',encoding='utf8')
        exe=tmp/('render.exe' if os.name=='nt' else 'render')
        subprocess.run([cc,'-O2','-std=c11',str(tmp/'render.c'),'-o',str(exe),'-lm'],check=True)
        frames=[]
        for size in sorted(set(SIZES + (1024,) + tuple(args.png_sizes))):
            raw=tmp/'pixels.rgba'
            subprocess.run([str(exe),str(size),str(raw)],check=True)
            im=Image.frombytes('RGBA',(size,size),raw.read_bytes())
            if size in args.png_sizes:
                im.save(ASSET/f'icon-{size}.png')
            if size==1024: im.save(ASSET/(STEM+'.png'))
            if size in SIZES:
                data=io.BytesIO(); im.save(data,format='PNG'); frames.append((size,data.getvalue()))
        offset=6+16*len(frames)
        directory=bytearray(struct.pack('<HHH',0,1,len(frames)))
        for size,data in frames:
            directory.extend(struct.pack('<BBBBHHII',size%256,size%256,0,0,1,32,len(data),offset))
            offset+=len(data)
        ico=args.out
        ico.parent.mkdir(parents=True, exist_ok=True)
        ico.write_bytes(directory+b''.join(data for _,data in frames))
        print(f'{APP}: exported SVG, PNG, 7-size ICO'+(' and runtime renderer' if HEADER else ''))
if __name__=='__main__': main()
