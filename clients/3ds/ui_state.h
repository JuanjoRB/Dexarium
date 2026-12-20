#pragma once
#include <stdio.h>
#include <stdbool.h>
#include <time.h>
#define LINK_VERSION "0.17.0"
static inline bool transferChoice(bool receiving,int direction){return direction==0?receiving:direction>0;}
static inline int adjacentTab(int current,int direction){return (current+direction+4)%4;}
static inline void headerInfo(char *buffer,size_t size,int count,time_t now){
    struct tm *local=localtime(&now);
    char clock[6]="--:--";
    if(local)strftime(clock,sizeof clock,"%H:%M",local);
    snprintf(buffer,size,"v%s   %d titles   %s",LINK_VERSION,count>0?count:0,clock);
}
