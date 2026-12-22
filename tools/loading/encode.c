#include <ogg/ogg.h>
#include <theora/theoraenc.h>
#include <stdlib.h>
#include <stdint.h>
#include <stdio.h>
#define CHECK(x) do { if(!(x)) { fprintf(stderr,"Failed: %s\n", #x); return 1; } } while(0)
#define W 1280
#define H 800
#define SZ (W*H*3)
#define N 108
static uint8_t rgb[SZ],Y[W*H],U[W*H/4],V[W*H/4];
static FILE *out;
static ogg_stream_state os;
static void drain(int flush){
 ogg_page page;
 while ((flush?ogg_stream_flush:ogg_stream_pageout)(&os,&page)) {
  fwrite(page.header,1,page.header_len,out);fwrite(page.body,1,page.body_len,out);
 }
}
static void convert(unsigned char *p){
 for(int i=0;i<W*H;i++,p+=3){
  Y[i]=16+((66*p[0]+129*p[1]+25*p[2]+128)>>8);
 }
 p-=SZ;
 for(int y=0;y<H;y+=2)for(int x=0;x<W;x+=2){
  int idx=y/2*(W/2)+x/2;
  const uint8_t *a=p+(y*W+x)*3;
  const uint8_t *b=a+W*3;
  int r=a[0]+a[3]+b[0]+b[3],g=a[1]+a[4]+b[1]+b[4],blue=a[2]+a[5]+b[2]+b[5];
  U[idx]=128+((-38*r-74*g+112*blue+512)>>10);
  V[idx]=128+((112*r-94*g-18*blue+512)>>10);
 }
}
int main(int argc,char **argv){
 CHECK(argc==4);
 int id,quality=atoi(argv[3]);
 CHECK(sscanf(argv[1],"shot%d.rgb",&id)==1 && id>=0 && id<=100 && quality>=0 && quality<=63);
 FILE *in=fopen(argv[1],"rb"); CHECK(in);
 CHECK(fseek(in,0,SEEK_END)==0);
 long size=ftell(in);rewind(in);
 CHECK(size==N*SZ || size==(N+12)*SZ);
 int overlap=size/SZ-N;
 // Keep the first half second for the smooth transition at the end.
 static uint8_t src[12][SZ];
 CHECK(fread(src,SZ,overlap,in)==(size_t)overlap);
 out=fopen(argv[2],"wb");CHECK(out);
 CHECK(ogg_stream_init(&os,5000+id)==0);
 th_info info;th_info_init(&info);
 info.frame_width=info.pic_width=W;info.frame_height=info.pic_height=H;
 info.fps_numerator=24; info.fps_denominator=1;
 info.aspect_numerator=info.aspect_denominator=1;
 info.colorspace=TH_CS_ITU_REC_470BG;
 info.pixel_fmt=TH_PF_420;
 info.quality=atoi(argv[3]);info.keyframe_granule_shift=6;
 th_enc_ctx *enc=th_encode_alloc(&info);CHECK(enc);
 int speed=2;th_encode_ctl(enc,TH_ENCCTL_SET_SPLEVEL,&speed,sizeof(speed));
 th_comment c;th_comment_init(&c);
 th_comment_add_tag(&c,"TITLE","TrackLab"); th_comment_add_tag(&c,"ARTIST","KodeFoxx");
 ogg_packet op;
 while(th_encode_flushheader(enc,&c,&op)>0){ogg_stream_packetin(&os,&op);drain(1);}
 th_ycbcr_buffer planes={{W,H,W,Y},{W/2,H/2,W/2,U},{W/2,H/2,W/2,V}};
 for(int i=0;i<N;i++){
  CHECK(fread(rgb,SZ,1,in)==1);unsigned char *a=rgb;
  if(i>=N-overlap) {
   int j=i-N+overlap;
   unsigned char *b=src[j];
   float t=(float)(j+1)/overlap;
   int w=(int)(256*t*t*(3-2*t)+.5);
   for(int k=0;k<SZ;k++)rgb[k]=(a[k]*(256-w)+b[k]*w+128)>>8;
   a=rgb;
  }
  convert(a);
  CHECK(!th_encode_ycbcr_in(enc,planes));
  while (th_encode_packetout(enc,i==N-1,&op)>0){ogg_stream_packetin(&os,&op);drain(0);}
 }
 drain(1);printf("%s %ld bytes quality %s\n",argv[2],ftell(out),argv[3]);CHECK(!ferror(out));CHECK(fclose(out)==0);ogg_stream_clear(&os);th_encode_free(enc);th_comment_clear(&c);th_info_clear(&info);fclose(in);return 0;
}
