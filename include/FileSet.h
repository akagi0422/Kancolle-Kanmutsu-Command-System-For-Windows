#ifndef FileSet_H
#define FileSet_H

#define CSV_FILE_NAME "KanmutsuListGBK.csv" // 待读取的舰娘名单文件名
#define PATH_LEN 512 // 路径缓冲区长度
extern char csv_path[PATH_LEN]; // 运行期确定的 CSV 路径 由 main 里决定

#define MAX_ROWS 600
#define MAX_CLOS 59
#define USEFUL_CLOS 6
#define SEA_CLOS 4 // 出击海域在 CSV 中的列号
#define MAX_SEA 999

typedef struct {
    int ID;
    char name[50];
    int sea;
    char type[20];
    int speed;
    int level;
} KanmutsuData;

// 改为 extern 声明
extern char *CSVData[MAX_ROWS][MAX_CLOS];
extern char *UsefulData[MAX_ROWS][USEFUL_CLOS];
extern char sea_name[MAX_SEA][50];
extern int AR_num;
extern int BB_num;
extern int LHA_num;
extern int CV_num;
extern int AV_num;
extern int DE_num;
extern int AS_num;
extern int SSV_num;
extern int SS_num;
extern int CT_num;
extern int CAV_num;
extern int BBV_num;
extern int CVB_num;
extern int AO_num;
extern int CL_num;
extern int CVL_num;
extern int CA_num;
extern int CLT_num;
extern int DD_num;
extern int EXSea_num;

extern KanmutsuData Kanmutsu[MAX_ROWS];
extern KanmutsuData Kanmutsu_copy[MAX_ROWS];
extern KanmutsuData AR[10];
extern KanmutsuData BB[80];
extern KanmutsuData LHA[15];
extern KanmutsuData CV[50];
extern KanmutsuData AV[20];
extern KanmutsuData DE[50];
extern KanmutsuData AS[10];
extern KanmutsuData SSV[20];
extern KanmutsuData SS[40];
extern KanmutsuData CT[10];
extern KanmutsuData CAV[20];
extern KanmutsuData BBV[20];
extern KanmutsuData CVB[20];
extern KanmutsuData AO[20];
extern KanmutsuData CL[80];
extern KanmutsuData CVL[40];
extern KanmutsuData CA[60];
extern KanmutsuData CLT[20];
extern KanmutsuData DD[400];

#endif // FileSet_H
